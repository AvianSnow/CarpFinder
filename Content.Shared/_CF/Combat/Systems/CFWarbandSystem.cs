using System.Numerics;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

[RegisterComponent]
public sealed partial class CFMonsterFerocityComponent : Component;

[RegisterComponent]
public sealed partial class CFOrcBattleCryComponent : Component
{
    public readonly HashSet<EntityUid> Inspired = new();
}

[RegisterComponent]
public sealed partial class CFHobgoblinFormationComponent : Component;

[RegisterComponent]
public sealed partial class CFHobgoblinArcherComponent : Component
{
    public bool CrossbowHit;
}

/// <summary>Monster Core pp. 198-199 and 258-259. The monster reactions use the ordinary reaction budget.</summary>
public sealed partial class CFWarbandSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFBonusSystem _bonuses = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly ProtoId<CFTraitPrototype>[] CryTraits = ["Auditory", "Emotion", "Mental"];

    public bool TryFerocity(EntityUid uid, CFCombatantComponent combat)
    {
        if (!_net.IsServer || combat.Wounded >= 3 || combat.CurrentHp != 0
            || !HasComp<CFMonsterFerocityComponent>(uid) || _conditions.Incapacitated(uid)
            || !TryComp(uid, out CFCombatOptionsComponent? options)
            || !CFReactions.CanSpend(options, CFReactions.Granted))
            return false;

        CFReactions.Spend(options, CFReactions.Granted);
        Dirty(uid, options);
        combat.Wounded++;
        combat.CurrentHp = 1;
        Dirty(uid, combat);
        _popup.PopupEntity(Loc.GetString("cf-monster-ferocity"), uid);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnFight(Entity<CFOrcBattleCryComponent> ent, ref CFFightStartedEvent args)
    {
        if (_net.IsServer && !HasComp<ActorComponent>(ent))
            TryBattleCry(ent);
    }

    [SubscribeLocalEvent]
    private void OnGetButtons(Entity<CFOrcBattleCryComponent> ent, ref CFGetMonsterButtonsEvent args)
    {
        args.Buttons.Add(new CFMonsterButtonOffer("CFActMonsterBattleCry"));
    }

    [SubscribeLocalEvent]
    private void OnButtonPressed(Entity<CFOrcBattleCryComponent> ent, ref CFMonsterButtonPressedEvent args)
    {
        if (args.Button == CFMonsterButton.BattleCry)
            args.Done = TryBattleCry(ent);
    }

    private static string Source(EntityUid commander) => $"battle-cry:{commander}";

    public bool TryBattleCry(EntityUid commander)
    {
        if (!_net.IsServer || !TryComp(commander, out CFOrcBattleCryComponent? cry)
            || !_mobs.IsAlive(commander) || _conditions.Incapacitated(commander)
            || _conditions.Has(commander, CFConditionKind.Asleep)
            || _conditions.Has(commander, CFConditionKind.Paralyzed)
            || cry.Inspired.Count != 0 || !_actions.TrySpendActions(commander, 1))
            return false;

        var here = _transform.GetMapCoordinates(commander);
        const float radius = 60f / CFMelee.FeetPerTile;
        cry.Inspired.Add(commander);
        foreach (var (uid, traits) in _lookup.GetEntitiesInRange<CFTraitComponent>(here, radius))
        {
            if (uid == commander || !traits.HasTrait("Orc") || !HasComp<CFCombatantComponent>(uid)
                || !_mobs.IsAlive(uid) || _factions.GetAlliance(commander, uid) != CFAlliance.Party
                || Vector2.Distance(here.Position, _transform.GetWorldPosition(uid)) > radius)
                continue;
            cry.Inspired.Add(uid);
        }

        var source = Source(commander);
        foreach (var uid in cry.Inspired)
        {
            if (_conditions.Deafened(uid) || _conditions.IsImmuneToTraits(uid, CryTraits))
                continue;
            _bonuses.AddBonus(uid, CFBonusStat.AttackRoll, CFBonusType.Status, 1, 6f, source: source, label: Loc.GetString("cf-factor-battle-cry"));
            _bonuses.AddBonus(uid, CFBonusStat.Damage, CFBonusType.Status, 1, 6f, source: source);
        }

        _popup.PopupEntity(Loc.GetString("cf-orc-battle-cry"), commander);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnCommanderTurn(Entity<CFOrcBattleCryComponent> ent, ref CFTurnRefilledEvent args)
    {
        var source = Source(ent);
        foreach (var uid in ent.Comp.Inspired)
        {
            if (!TerminatingOrDeleted(uid))
                _bonuses.RemoveBonusesFrom(uid, source);
        }
        ent.Comp.Inspired.Clear();
    }

    public int Formation(EntityUid uid, bool areaReflex = false)
    {
        if (!HasComp<CFHobgoblinFormationComponent>(uid))
            return 0;

        var here = _transform.GetMapCoordinates(uid);
        var allies = 0;
        foreach (var (other, _) in _lookup.GetEntitiesInRange<CFCombatantComponent>(here, CFMelee.MeleeRange))
        {
            if (uid == other || !_mobs.IsAlive(other) || _factions.GetAlliance(uid, other) != CFAlliance.Party
                || Vector2.Distance(here.Position, _transform.GetWorldPosition(other)) > CFMelee.MeleeRange
                || !_interaction.InRangeUnobstructed(uid, other, CFMelee.MeleeRange))
                continue;

            if (++allies == 2)
                return areaReflex ? 2 : 1;
        }

        return 0;
    }

    [SubscribeLocalEvent]
    private void OnArcherTurn(Entity<CFHobgoblinArcherComponent> ent, ref CFTurnRefilledEvent args)
    {
        ent.Comp.CrossbowHit = false;
    }

    public bool Crossbow(EntityUid user, CFStrikeWeaponStats weapon)
    {
        return weapon.Ranged && HasComp<CFHobgoblinArcherComponent>(user)
            && CompOrNull<CFWeaponComponent>(weapon.Item)?.Group == CFWeaponGroup.Crossbow;
    }

    public bool FirstCrossbowHit(EntityUid user, CFStrikeWeaponStats weapon)
    {
        if (!Crossbow(user, weapon) || !TryComp(user, out CFHobgoblinArcherComponent? archer) || archer.CrossbowHit)
            return false;

        archer.CrossbowHit = true;
        return true;
    }
}
