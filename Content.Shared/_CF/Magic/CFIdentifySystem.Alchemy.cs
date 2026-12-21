using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Items;
using Content.Shared.CF.Traits;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Magic;

[RegisterComponent]
public sealed partial class CFAlchemistsToolkitComponent : Component;

[Serializable, NetSerializable]
public sealed partial class CFIdentifyAlchemyEvent : SimpleDoAfterEvent;

/// <summary>Identify Alchemy, Player Core. Use Crafting and a toolkit for alchemical items.</summary>
public sealed partial class CFIdentifySystem
{
    private static readonly ProtoId<CFTraitPrototype> Alchemical = "Alchemical";
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private bool IsAlchemy(EntityUid item)
    {
        return TryComp(item, out CFTraitComponent? traits) && traits.HasTrait(Alchemical);
    }

    private bool CanIdentify(EntityUid item) => IsAlchemy(item) || _magic.IsMagical(item);

    private bool HasToolkit(EntityUid user)
    {
        if (_hands.CountFreeHands(user) < 1)
            return false;
        if (_inventory.TryGetSlotEntity(user, "belt", out var belt) && HasComp<CFAlchemistsToolkitComponent>(belt))
            return true;
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (HasComp<CFAlchemistsToolkitComponent>(held))
                return true;
        }
        return false;
    }

    private bool CanTestAlchemy(EntityUid user, EntityUid item)
    {
        return HasComp<CFItemComponent>(item) && IsAlchemy(item) && !Knows(user, item)
            && TryComp(user, out CFCombatantComponent? combat) && HasComp<CFAbilityScoreComponent>(user)
            && CFDefense.SkillRank(_prototypes, combat, "Crafting") >= CFProficiencyRank.Trained
            && _mobs.IsAlive(user) && HasToolkit(user) && _interaction.InRangeUnobstructed(user, item);
    }

    private void AddAlchemyVerb(EntityUid user, EntityUid item, ref GetVerbsEvent<ExamineVerb> args)
    {
        args.Verbs.Add(new ExamineVerb
        {
            Text = Loc.GetString("cf-identify-alchemy"),
            Message = Loc.GetString("cf-identify-alchemy-requirements"),
            Disabled = !CanTestAlchemy(user, item),
            Category = VerbCategory.Examine,
            Act = () => StartAlchemy(user, item),
        });
    }

    public bool StartAlchemy(EntityUid user, EntityUid item)
    {
        if (!_net.IsServer || !CanTestAlchemy(user, item))
            return false;
        EnsureComp<CFMagicKnowledgeComponent>(user);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, 15f,
            new CFIdentifyAlchemyEvent(), eventTarget: user, target: item)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    [SubscribeLocalEvent]
    private void OnAlchemyTested(Entity<CFMagicKnowledgeComponent> ent, ref CFIdentifyAlchemyEvent args)
    {
        if (!_net.IsServer || args.Cancelled || args.Handled || args.Target is not { } item || !CanTestAlchemy(ent, item))
            return;
        args.Handled = true;
        var check = _conditions.RollSkillAgainst(ent, "Crafting", CFAbility.Intelligence, Dc(item), out _);
        if (check == CFDegree.Failure)
        {
            _popup.PopupEntity(Loc.GetString("cf-identify-alchemy-failure"), ent, ent);
            return;
        }

        var kind = KindOf(item);
        var result = check.IsSuccess() ? kind : Misidentify(item, kind);
        ent.Comp.Known[kind] = result;
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString("cf-identify-success", ("name", NameOf(result))), ent, ent);
    }
}
