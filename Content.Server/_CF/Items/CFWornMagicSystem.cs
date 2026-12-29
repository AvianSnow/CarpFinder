using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Items;
using Content.Shared.CF.Terrain;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Timing;

namespace Content.Server.CF.Items;

/// <summary>Gives the wearer of a <see cref="CFWornMagicComponent"/> what it does, and takes it away again.</summary>
public sealed partial class CFWornMagicSystem : EntitySystem
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    /// <summary>Neither full nor hungry: what a Ring of Sustenance keeps its wearer at.</summary>
    private const string Content = "Okay";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFDyingSystem _dying = default!;
    [Dependency] private CFTerrainSystem _terrain = default!;
    [Dependency] private SatiationSystem _satiation = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private CFArmorSystem _armor = default!;
    [Dependency] private CFReactionSystem _reactions = default!;

    [SubscribeLocalEvent]
    private void OnEquipped(Entity<CFWornMagicComponent> ent, ref ClothingGotEquippedEvent args)
    {
        if (!ent.Comp.Held)
            Begin(ent, args.Wearer);
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<CFWornMagicComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        if (!ent.Comp.Held)
            End(ent);
    }

    [SubscribeLocalEvent]
    private void OnHeld(Entity<CFWornMagicComponent> ent, ref GotEquippedHandEvent args)
    {
        if (ent.Comp.Held)
            Begin(ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnLetGo(Entity<CFWornMagicComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (ent.Comp.Held)
            End(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFWornMagicComponent> ent, ref ComponentShutdown args)
    {
        End(ent);
    }

    /// <summary>The actions go through stock's item actions, so they leave with the item by themselves.</summary>
    [SubscribeLocalEvent]
    private void OnGetActions(Entity<CFWornMagicComponent> ent, ref GetItemActionsEvent args)
    {
        if (ent.Comp.Held != args.InHands
            || args.SlotFlags is { } slot && (CompOrNull<ClothingComponent>(ent)?.Slots & slot) is null or SlotFlags.NONE)
        {
            return;
        }

        while (ent.Comp.ActionEntities.Count < ent.Comp.Actions.Count)
        {
            ent.Comp.ActionEntities.Add(null);
        }

        for (var i = 0; i < ent.Comp.Actions.Count; i++)
        {
            var action = ent.Comp.ActionEntities[i];
            args.AddAction(ref action, ent.Comp.Actions[i]);
            ent.Comp.ActionEntities[i] = action;
        }
    }

    /// <summary>What a character wears works again after its build was run anew, which clears everything it had.</summary>
    [SubscribeLocalEvent]
    private void OnReset(ref CFCharacterResetEvent args)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(args.Mob))
        {
            if (!TryComp(item, out CFWornMagicComponent? magic) || magic.Wearer != args.Mob)
                continue;

            // The new body numbers no longer hold what this gave.
            magic.GivenHitPoints = 0;
            End((item, magic));
            Begin((item, magic), args.Mob);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<CFWornMagicComponent>();
        while (query.MoveNext(out var uid, out var magic))
        {
            if (magic.Unarmored && magic.Wearer != null)
                RefreshBonuses((uid, magic));

            if (magic.Wearer is not { } wearer || now < magic.NextMinute || magic.HealPerMinute <= 0 && !magic.Sustains)
                continue;

            magic.NextMinute = now + Minute;
            EachMinute(magic, wearer);
        }
    }

    public void EachMinute(CFWornMagicComponent magic, EntityUid wearer)
    {
        if (magic.HealPerMinute > 0
            && TryComp(wearer, out CFCombatantComponent? combat)
            && !_dying.IsDown(combat)
            && combat.CurrentHp < combat.MaxHp)
        {
            _dying.RestoreHitPoints(wearer, magic.HealPerMinute);
        }

        if (!magic.Sustains)
            return;

        if (!TryComp(wearer, out SatiationComponent? satiation))
            return;

        foreach (var need in new[] { SatiationSystem.Hunger, SatiationSystem.Thirst })
        {
            if (_satiation.IsValueInRange((wearer, satiation), need, below: Content))
                _satiation.SetValue((wearer, satiation), need, Content);
        }
    }

    private static string Source(EntityUid item) => $"worn:{item}";

    private void Begin(Entity<CFWornMagicComponent> ent, EntityUid wearer)
    {
        End(ent);
        ent.Comp.Wearer = wearer;
        ent.Comp.NextMinute = _timing.CurTime + Minute;
        var source = Source(ent);
        RefreshBonuses(ent);
        while (ent.Comp.Lent.Count < ent.Comp.Reactions.Count)
        {
            var i = ent.Comp.Lent.Count;
            ent.Comp.Lent.Add(new CFKnownReaction { Reaction = ent.Comp.Reactions[i], Key = $"{source}:{i}", Item = ent });
        }

        foreach (var known in ent.Comp.Lent)
        {
            _reactions.Lend(wearer, known, CompOrNull<CFItemComponent>(ent)?.Level ?? 1);
        }

        foreach (var resistance in ent.Comp.Resistances)
        {
            _bonuses.AddSourcedResistance(wearer, source, new CFActiveResistance
            {
                DamageType = resistance.DamageType,
                Amount = resistance.Amount,
            });
        }

        if (ent.Comp.HitPoints > 0 && TryComp(wearer, out CFCombatantComponent? combat))
        {
            ent.Comp.GivenHitPoints = ent.Comp.HitPoints;
            combat.MaxHp += ent.Comp.HitPoints;
            // A belt is no cure for dying.
            if (!_dying.IsDown(combat))
                combat.CurrentHp += ent.Comp.HitPoints;

            Dirty(wearer, combat);
            _dying.SyncHealthBar(wearer, combat);
        }

        RefreshTerrain(wearer);
    }

    /// <summary>Puts the item's bonuses on its wearer, or takes them off while the armor under them gets in the way.</summary>
    private void RefreshBonuses(Entity<CFWornMagicComponent> ent)
    {
        if (ent.Comp.Wearer is not { } wearer)
            return;

        var on = !ent.Comp.Unarmored || !_armor.TryGetWornArmor(wearer, out var armor) || armor.Comp.Category == CFArmorCategory.Unarmored;
        if (on == ent.Comp.BonusesOn)
            return;

        ent.Comp.BonusesOn = on;
        if (!on)
        {
            _bonuses.RemoveBonusesFrom(wearer, Source(ent));
            return;
        }

        foreach (var bonus in ent.Comp.Bonuses)
        {
            _bonuses.AddPermanentBonus(wearer, bonus.Stat, bonus.Type, bonus.Value, bonus.Trait, bonus.Skill?.Id, Source(ent));
        }
    }

    private void End(Entity<CFWornMagicComponent> ent)
    {
        if (ent.Comp.Wearer is not { } wearer)
            return;

        ent.Comp.Wearer = null;
        ent.Comp.BonusesOn = false;
        var given = ent.Comp.GivenHitPoints;
        ent.Comp.GivenHitPoints = 0;
        if (TerminatingOrDeleted(wearer))
            return;

        _bonuses.RemoveBonusesFrom(wearer, Source(ent));
        _bonuses.RemoveResistancesFrom(wearer, Source(ent));
        foreach (var known in ent.Comp.Lent)
        {
            _reactions.Remove(wearer, known.Key);
        }

        if (given > 0 && TryComp(wearer, out CFCombatantComponent? combat))
        {
            combat.MaxHp = Math.Max(1, combat.MaxHp - given);
            // Taking it off never knocks anyone out.
            if (!_dying.IsDown(combat))
                combat.CurrentHp = Math.Max(1, combat.CurrentHp - given);

            Dirty(wearer, combat);
            _dying.SyncHealthBar(wearer, combat);
        }

        RefreshTerrain(wearer);
    }

    private void RefreshTerrain(EntityUid wearer)
    {
        var causes = new HashSet<CFTerrainCause>();
        foreach (var item in _inventory.GetHandOrInventoryEntities(wearer))
        {
            if (TryComp(item, out CFWornMagicComponent? magic) && magic.Wearer == wearer)
                causes.UnionWith(magic.IgnoresTerrain);
        }

        if (causes.Count > 0 || HasComp<CFTerrainWalkerComponent>(wearer))
            _terrain.Walker(wearer).GearIgnores = causes;
    }
}
