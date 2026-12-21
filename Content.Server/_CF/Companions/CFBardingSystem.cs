using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Companions;

/// <summary>Companions have printed defenses, so apply only the worn item's contribution.</summary>
public sealed partial class CFBardingSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    private const string Slot = "outerClothing";

    private bool Fits(CFCompanionComponent pet, CFBardingComponent armor)
    {
        return _prototypes.TryIndex<CFPetPrototype>(pet.PetId, out var type)
            && (type.Kind == CFPetKind.Companion || armor.FitsRat && pet.PetId == "CFFamiliarRat");
    }

    [SubscribeLocalEvent]
    private void OnTryEquip(Entity<CFBardingComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        if (args.Slot != Slot || !TryComp(args.EquipTarget, out CFCompanionComponent? pet) || !Fits(pet, ent.Comp))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFCompanionComponent> ent, ref GetVerbsEvent<EquipmentVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || args.User != ent.Comp.Summoner)
            return;

        var owner = args.User;
        if (_inventory.TryGetSlotEntity(ent, Slot, out var worn) && HasComp<CFBardingComponent>(worn))
        {
            args.Verbs.Add(new EquipmentVerb
            {
                Text = Loc.GetString("cf-pet-barding-remove"),
                Act = () => _inventory.TryUnequip(ent.Owner, Slot),
            });
        }
        else if (args.Using is { } held && TryComp(held, out CFBardingComponent? armor) && Fits(ent.Comp, armor))
        {
            args.Verbs.Add(new EquipmentVerb
            {
                Text = Loc.GetString("cf-pet-barding-fit"),
                Act = () => _inventory.TryEquip(owner, ent.Owner, held, Slot),
            });
        }
    }

    [SubscribeLocalEvent]
    private void OnEquipped(Entity<CFBardingComponent> ent, ref GotEquippedEvent args)
    {
        if (args.Slot == Slot)
            ChangeBarding(args.EquipTarget, ent.Comp.Kind);
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<CFBardingComponent> ent, ref GotUnequippedEvent args)
    {
        if (args.Slot == Slot)
            ChangeBarding(args.EquipTarget, "");
    }

    private void ChangeBarding(EntityUid uid, string kind)
    {
        if (TerminatingOrDeleted(uid) || !TryComp(uid, out CFCompanionComponent? pet)
            || !TryComp(uid, out CFCombatantComponent? combat)
            || !_prototypes.TryIndex<CFPetPrototype>(pet.PetId, out var type) || pet.Barding == kind)
            return;

        var before = CFPetMath.BardingOf(pet.Barding);
        var after = CFPetMath.BardingOf(kind);
        var dexterity = type.UsesMaster ? 0 :
            CompOrNull<CFAbilityScoreComponent>(uid)?.AbilityModifiers.GetValueOrDefault(CFAbility.Dexterity, type.Dexterity) ?? type.Dexterity;
        combat.ArmorClass += CFPetMath.BardingAdjustment(dexterity, after)
                             - CFPetMath.BardingAdjustment(dexterity, before);
        pet.Barding = after.Id;

        if (before.SpeedPenalty != after.SpeedPenalty && combat.SpeedFeet > 0)
        {
            var old = combat.SpeedFeet;
            combat.SpeedFeet = Math.Max(5, old + before.SpeedPenalty - after.SpeedPenalty);
            if (TryComp(uid, out MovementSpeedModifierComponent? move))
            {
                var scale = (float) combat.SpeedFeet / old;
                _movement.ChangeBaseSpeed(uid, move.BaseWalkSpeed * scale, move.BaseSprintSpeed * scale, move.BaseAcceleration);
            }
        }

        Dirty(uid, combat);
    }
}
