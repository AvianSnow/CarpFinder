using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Verbs;

namespace Content.Server.CF.Companions;

public sealed partial class CFCompanionBannerSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;
    [Dependency] private CFTacticSystem _tactics = default!;

    private const string Slot = CFTacticSystem.BannerSlot;

    private bool MayAttach(EntityUid user, CFCompanionComponent pet)
    {
        return user == pet.Summoner && pet.PetId.Length > 0
            && _features.HasFeat(user, "CFCommandersCompanion")
            && HasComp<CFAuraComponent>(user) && _tactics.BannerBearer(user) == null;
    }

    public void AddVerbs(Entity<CFCompanionComponent> ent, GetVerbsEvent<EquipmentVerb> args)
    {
        var owner = args.User;
        if (_inventory.TryGetSlotEntity(ent, Slot, out var item) && HasComp<CFCommanderBannerComponent>(item))
        {
            args.Verbs.Add(new EquipmentVerb
            {
                Text = Loc.GetString("cf-pet-banner-remove"),
                Act = () => _inventory.TryUnequip(ent.Owner, Slot),
            });
        }
        else if (args.Using is { } held && HasComp<CFCommanderBannerComponent>(held) && MayAttach(owner, ent.Comp))
        {
            args.Verbs.Add(new EquipmentVerb
            {
                Text = Loc.GetString("cf-pet-banner-fit"),
                Act = () => _inventory.TryEquip(owner, ent.Owner, held, Slot),
            });
        }
    }

    [SubscribeLocalEvent]
    private void OnTryEquip(Entity<CFCommanderBannerComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        if (args.Slot == Slot && (!TryComp(args.EquipTarget, out CFCompanionComponent? pet) || !MayAttach(args.User, pet)))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnEquipped(Entity<CFCommanderBannerComponent> ent, ref GotEquippedEvent args)
    {
        if (args.Slot != Slot || !TryComp(args.EquipTarget, out CFCompanionComponent? pet)
            || !TryComp(pet.Summoner, out CFAuraComponent? aura))
            return;

        aura.BannerBearer = args.EquipTarget;
        Dirty(pet.Summoner, aura);
    }

    [SubscribeLocalEvent]
    private void OnUnequipped(Entity<CFCommanderBannerComponent> ent, ref GotUnequippedEvent args)
    {
        if (args.Slot != Slot || !TryComp(args.EquipTarget, out CFCompanionComponent? pet)
            || !TryComp(pet.Summoner, out CFAuraComponent? aura) || aura.BannerBearer != args.EquipTarget)
            return;

        aura.BannerBearer = null;
        Dirty(pet.Summoner, aura);
    }
}
