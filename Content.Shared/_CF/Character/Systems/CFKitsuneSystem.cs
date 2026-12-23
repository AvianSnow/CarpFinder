using Content.Shared.CF.Actions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Time;
using Content.Shared.CF.Traits;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Character;

[RegisterComponent]
public sealed partial class CFKitsuneShapeComponent : Component;

[RegisterComponent]
public sealed partial class CFKitsuneComponent : Component
{
    public bool Fox;
    public bool Dark;
    public bool Celestial;
    public bool Changed;
    public TimeSpan FearReady;
    public TimeSpan PrivilegeUntil;
}

[RegisterComponent]
public sealed partial class CFStarOrbComponent : Component
{
    public EntityUid? Orb;
    public bool Dormant;
    public bool Rekindle;
}

[RegisterComponent]
public sealed partial class CFKitsuneFoxComponent : Component
{
    public CFSize OriginalSize;
    public int Scent;
    public bool LowLight;
    public bool AddedAnimal;
    public bool Scamper;
    public int JumpBonus;
    public Dictionary<string, int?> OldSkills = new();
    public float Run;
    public TimeSpan LastStep;
}

public sealed partial class CFKitsuneSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    public void BeforeRebuild(EntityUid mob, string? ancestry, string? heritage, IReadOnlyList<CFFeatPrototype> feats)
    {
        if (TryComp(mob, out CFKitsuneComponent? kit))
        {
            if (kit.Changed)
                EntityManager.System<CFBattleFormSystem>().End(mob);

            if (ancestry != "Kitsune" || heritage == null)
                RemComp<CFKitsuneComponent>(mob);
            else
            {
                kit.Dark = heritage == "DarkFieldsKitsune";
                kit.Fox = kit.Dark || heritage == "EarthlyWildsKitsune";
                kit.Celestial = heritage == "CelestialEnvoyKitsune";
            }
        }

        if (!TryComp(mob, out CFStarOrbComponent? orb))
            return;

        var keep = false;
        orb.Rekindle = false;
        foreach (var feat in feats)
        {
            keep |= feat.ID == "CFStarOrb";
            orb.Rekindle |= feat.ID == "CFRekindledLight";
        }
        if (ancestry == "Kitsune" && keep)
            return;

        if (orb.Orb is { } stone && !TerminatingOrDeleted(stone))
            QueueDel(stone);
        RemComp<CFStarOrbComponent>(mob);
    }

    [SubscribeLocalEvent]
    private void OnFoxMove(Entity<CFKitsuneFoxComponent> ent, ref MoveEvent args)
    {
        if (!ent.Comp.Scamper || args.OnlyRotation)
            return;

        var distance = (args.NewPosition.Position - args.OldPosition.Position).Length();
        if (args.ParentChanged || distance > 1.5f || CompOrNull<InputMoverComponent>(ent)?.WishDir.LengthSquared() is not > 0
            || TryComp(ent, out CFZPhysicsComponent? z) && z.LocalPosition > z.CachedGroundHeight + 0.1f)
        {
            ent.Comp.Run = 0;
            return;
        }

        if (_timing.CurTime - ent.Comp.LastStep > TimeSpan.FromSeconds(0.5))
            ent.Comp.Run = 0;
        ent.Comp.Run += distance;
        ent.Comp.LastStep = _timing.CurTime;
    }

    public bool CanScamper(EntityUid mob) => CompOrNull<CFKitsuneFoxComponent>(mob) is { Run: >= 4f } fox
        && _timing.CurTime - fox.LastStep <= TimeSpan.FromSeconds(0.5);

    [SubscribeLocalEvent]
    private void OnShape(Entity<CFKitsuneShapeComponent> action, ref CFActivityInstantEvent args)
    {
        if (!args.Handled && _net.IsServer)
            args.Handled = ChangeShape(args.Performer, Comp<CFBattleFormSpellComponent>(action));
    }

    public bool ChangeShape(EntityUid user, CFBattleFormSpellComponent spell)
    {
        if (!TryComp(user, out CFKitsuneComponent? kit) || !TryComp(user, out CFCombatantComponent? combat)
            || !_mobs.IsAlive(user) || _conditions.Incapacitated(user))
            return false;

        var forms = EntityManager.System<CFBattleFormSystem>();
        if (kit.Changed)
        {
            forms.End(user);
            return true;
        }

        if (HasComp<CFBattleFormComponent>(user) || HasComp<CFHumanoidFormComponent>(user))
            return false;

        // Change Shape has no turn limit. The regular dismiss and polymorph paths still restore the body.
        forms.Apply(user, spell, spell.Forms[kit.Fox ? 0 : 1], 1, atLeastSeconds: 315360000f);
        kit.Changed = true;
        if (!kit.Fox)
            return true;

        var fox = EnsureComp<CFKitsuneFoxComponent>(user);
        fox.OriginalSize = combat.Size;
        EntityManager.System<CFSizeSystem>().SetSize(user, combat, CFSize.Tiny);
        var senses = EnsureComp<CFSensesComponent>(user);
        fox.Scent = senses.ImpreciseFeet;
        fox.LowLight = senses.LowLightVision;
        senses.ImpreciseFeet = Math.Max(30, fox.Scent);
        senses.LowLightVision = true;
        Dirty(user, senses);
        var traits = EnsureComp<CFTraitComponent>(user);
        fox.AddedAnimal = traits.Traits.Add("Animal");
        Dirty(user, traits);
        var features = EntityManager.System<CFCharacterFeatureSystem>();
        features.RefreshVision(user);
        fox.Scamper = CompOrNull<CFCombatOptionsComponent>(user)?.VulpineScamper == true;
        if (fox.Scamper && combat.SpeedFeet > 20)
            EntityManager.System<CFBonusSystem>().AddPermanentBonus(user, CFBonusStat.Speed, CFBonusType.Untyped,
                combat.SpeedFeet - 20, source: "kitsune-scamper");

        var abilities = EnsureComp<CFAbilityScoreComponent>(user);
        foreach (var skill in new[] { "Athletics", "Acrobatics", "Stealth" })
        {
            fox.OldSkills[skill] = combat.PrintedSkills.TryGetValue(skill, out var old) ? old : null;
            var own = CFDefense.SkillModifier(_prototypes, combat, abilities, skill,
                skill == "Athletics" ? CFAbility.Strength : CFAbility.Dexterity);
            if (skill == "Athletics" && fox.Scamper)
                fox.JumpBonus = own + 4;
            combat.PrintedSkills[skill] = skill == "Athletics" ? -4 : Math.Max(own, 10);
        }

        combat.ArmorClass = 15 + combat.Level;
        Dirty(user, combat);
        return true;
    }

    public void RestoreBody(EntityUid user, CFKitsuneComponent kit)
    {
        kit.Changed = false;
        if (!TryComp(user, out CFKitsuneFoxComponent? fox))
            return;

        if (TryComp(user, out CFCombatantComponent? combat))
        {
            EntityManager.System<CFSizeSystem>().SetSize(user, combat, fox.OriginalSize);
            foreach (var (skill, old) in fox.OldSkills)
            {
                if (old.HasValue)
                    combat.PrintedSkills[skill] = old.Value;
                else
                    combat.PrintedSkills.Remove(skill);
            }
            Dirty(user, combat);
        }
        if (TryComp(user, out CFSensesComponent? senses))
        {
            senses.LowLightVision = fox.LowLight;
            senses.ImpreciseFeet = fox.Scent;
            Dirty(user, senses);
            EntityManager.System<CFCharacterFeatureSystem>().RefreshVision(user);
        }
        if (fox.AddedAnimal && TryComp(user, out CFTraitComponent? traits))
        {
            traits.Traits.Remove("Animal");
            Dirty(user, traits);
        }
        EntityManager.System<CFBonusSystem>().RemoveBonusesFrom(user, "kitsune-scamper");
        RemComp<CFKitsuneFoxComponent>(user);
    }

    private bool Spend(EntityUid user)
    {
        if (!_net.IsServer || !_mobs.IsAlive(user) || _conditions.Incapacitated(user)
            || !TryComp(user, out CFCombatOptionsComponent? options) || !CFReactions.CanSpend(options, CFReactions.Granted))
            return false;

        CFReactions.Spend(options, CFReactions.Granted);
        Dirty(user, options);
        return true;
    }

    public bool InvokePrivilege(EntityUid user)
    {
        if (CompOrNull<CFKitsuneComponent>(user) is not { Celestial: true } kit)
            return false;
        if (kit.PrivilegeUntil > _timing.CurTime)
            return true;
        if (!Spend(user))
            return false;
        kit.PrivilegeUntil = _timing.CurTime + TimeSpan.FromSeconds(6);
        _popup.PopupEntity(Loc.GetString("cf-kitsune-privilege"), user);
        return true;
    }

    public void Invigorate(EntityUid target)
    {
        if (!_net.IsServer)
            return;

        var hp = Math.Max(3, CompOrNull<CFCombatantComponent>(target)?.Level ?? 1);
        var here = _transform.GetMapCoordinates(target);
        foreach (var (owner, kit) in _lookup.GetEntitiesInRange<CFKitsuneComponent>(here, 12f))
        {
            if (!kit.Dark || kit.FearReady > _timing.CurTime || !here.InRange(_transform.GetMapCoordinates(owner), 12f)
                || CompOrNull<CFCombatantComponent>(owner)?.TemporaryHp >= hp || !Spend(owner))
                continue;

            var clocks = EntityQueryEnumerator<CFTimeComponent>();
            var delay = clocks.MoveNext(out var clock) && clock.TryGetRealSeconds(3600f, CFTimeScale.CarpFinder, out var seconds)
                ? seconds : 900f;
            kit.FearReady = _timing.CurTime + TimeSpan.FromSeconds(delay);
            EntityManager.System<CFTemporaryHpSystem>().Grant(owner, hp, 60f, "invigorating-fear");
            _popup.PopupEntity(Loc.GetString("cf-kitsune-fear"), owner);
        }
    }

    public void EnsureOrb(EntityUid owner, CFStarOrbComponent orb)
    {
        if (!_net.IsServer || orb.Orb is { } existing && !TerminatingOrDeleted(existing))
            return;

        var stone = Spawn("CFKitsuneStarOrb", Transform(owner).Coordinates);
        orb.Orb = stone;
        EntityManager.System<SharedHandsSystem>().TryPickupAnyHand(owner, stone, animate: false);
    }

    public bool TryRekindle(EntityUid target, CFCombatantComponent combat)
    {
        var owners = EntityQueryEnumerator<CFStarOrbComponent, CFCombatantComponent>();
        while (owners.MoveNext(out var owner, out var orb, out var source))
        {
            if (!orb.Rekindle || orb.Dormant || orb.Orb is not { } stone || TerminatingOrDeleted(stone)
                || !_transform.GetMapCoordinates(stone).InRange(_transform.GetMapCoordinates(target), 6f)
                || owner != target && EntityManager.System<CFFactionSystem>().CanHarm(owner, target)
                || !Spend(owner))
                continue;

            orb.Dormant = true;
            combat.CurrentHp = Math.Min(combat.MaxHp, 1 + source.Level);
            combat.Wounded++;
            Dirty(target, combat);
            EntityManager.System<CFDyingSystem>().SyncHealthBar(target, combat);
            _popup.PopupEntity(Loc.GetString("cf-kitsune-rekindle"), target);
            return true;
        }
        return false;
    }
}
