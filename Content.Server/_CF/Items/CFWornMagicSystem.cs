using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF.Alchemy;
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
using Robust.Shared.Containers;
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
    [Dependency] private SharedContainerSystem _containers = default!;

    [SubscribeLocalEvent]
    private void OnEquipped(Entity<CFWornMagicComponent> ent, ref ClothingGotEquippedEvent args)
    {
        if (!ent.Comp.Held || ent.Comp.Carried)
            Begin(ent, args.Wearer);
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<CFWornMagicComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        if (!ent.Comp.Held || ent.Comp.Carried)
            End(ent);
    }

    [SubscribeLocalEvent]
    private void OnHeld(Entity<CFWornMagicComponent> ent, ref GotEquippedHandEvent args)
    {
        if (ent.Comp.Held || ent.Comp.Carried)
            Begin(ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnLetGo(Entity<CFWornMagicComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (ent.Comp.Held || ent.Comp.Carried)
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
        if (!ent.Comp.Carried && ent.Comp.Held != args.InHands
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
        foreach (var item in new List<EntityUid>(Carried(args.Mob)))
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

    /// <summary>Changes what an item does, on whoever wears it too: everything it gave comes off first and goes on again after.</summary>
    public void Change(Entity<CFWornMagicComponent> ent, Action<CFWornMagicComponent> change)
    {
        var wearer = ent.Comp.Wearer;
        End(ent);
        change(ent.Comp);
        if (wearer is { } who && !TerminatingOrDeleted(who))
            Begin(ent, who);
    }

    /// <summary>For what works with nobody wearing it, such as a potion that has been drunk. The caller sees to its actions.</summary>
    public void Start(Entity<CFWornMagicComponent> ent, EntityUid wearer) => Begin(ent, wearer);

    public void Stop(Entity<CFWornMagicComponent> ent) => End(ent);

    /// <summary>Everything on a creature that may be working for it: held, worn, or drunk (<c>CFDraughtSystem</c>).</summary>
    private IEnumerable<EntityUid> Carried(EntityUid uid)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(uid))
        {
            yield return item;
        }

        if (!_containers.TryGetContainer(uid, CFDraughtComponent.Container, out var drunk))
            yield break;

        foreach (var draught in drunk.ContainedEntities)
        {
            yield return draught;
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
                Weakness = resistance.Weakness,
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
        ent.Comp.Lending.Clear();
        foreach (var (name, entry) in ent.Comp.WearerHas)
        {
            if (!HasComp(wearer, entry.Component.GetType()))
                ent.Comp.Lending.Add(name);
        }

        EntityManager.AddComponents(wearer, ent.Comp.WearerHas, removeExisting: false);
        var began = new CFWornMagicBeganEvent(wearer);
        RaiseLocalEvent(ent, ref began);
    }

    /// <summary>Takes away what the item put on its wearer, unless something else it wears gives the same.</summary>
    private void TakeComponents(Entity<CFWornMagicComponent> ent, EntityUid wearer)
    {
        foreach (var name in ent.Comp.Lending)
        {
            var stays = false;
            foreach (var item in Carried(wearer))
            {
                if (!TryComp(item, out CFWornMagicComponent? magic) || magic.Wearer != wearer || !magic.WearerHas.ContainsKey(name))
                    continue;

                // It is the other item's to take away now.
                stays = true;
                magic.Lending.Add(name);
                break;
            }

            if (!stays)
                RemComp(wearer, ent.Comp.WearerHas[name].Component.GetType());
        }

        ent.Comp.Lending.Clear();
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
        TakeComponents(ent, wearer);
        var ended = new CFWornMagicEndedEvent(wearer);
        RaiseLocalEvent(ent, ref ended);
    }

    private void RefreshTerrain(EntityUid wearer)
    {
        var causes = new HashSet<CFTerrainCause>();
        var swim = 0;
        var breathes = false;
        var walks = false;
        var swims = false;
        var steps = false;
        foreach (var item in Carried(wearer))
        {
            if (!TryComp(item, out CFWornMagicComponent? magic) || magic.Wearer != wearer)
                continue;

            causes.UnionWith(magic.IgnoresTerrain);
            swim = Math.Max(swim, magic.SwimBonus);
            breathes |= magic.WaterBreathing;
            walks |= magic.WaterWalking;
            swims |= magic.SwimsAsLand;
            steps |= magic.FeatherStep;
        }

        if (causes.Count == 0 && swim == 0 && !breathes && !walks && !swims && !steps && !HasComp<CFTerrainWalkerComponent>(wearer))
            return;

        var walker = _terrain.Walker(wearer);
        walker.GearIgnores = causes;
        walker.GearSwimBonus = swim;
        walker.GearWaterBreathing = breathes;
        walker.GearWaterWalking = walks;
        walker.GearSwims = swims;
        walker.GearFeatherStep = steps;
        Dirty(wearer, walker);
    }
}
