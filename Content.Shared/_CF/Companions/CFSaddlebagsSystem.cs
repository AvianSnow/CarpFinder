using Content.Shared.CF.Factions;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Utility;

namespace Content.Shared.CF.Companions;

/// <summary>
/// Opens the saddlebags a pet wears from the pet's right-click menu. Stock only opens a worn bag for its wearer, and a
/// pet cannot open its own, so without this what was put in them could only be had by stripping the bags off.
/// </summary>
public sealed partial class CFSaddlebagsSystem : EntitySystem
{
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private InventorySystem _inventory = default!;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/open.svg.192dpi.png"));

    [SubscribeLocalEvent]
    private void OnRelayedVerbs(Entity<CFSaddlebagsComponent> ent, ref InventoryRelayedEvent<GetVerbsEvent<EquipmentVerb>> args)
    {
        var verbs = args.Args;
        var pet = args.Owner;
        var user = verbs.User;
        if (!verbs.CanAccess || !verbs.CanInteract || verbs.Hands == null || !HasComp<CFCompanionComponent>(pet))
            return;

        // Someone who could fight the pet has to strip the bags off, as from anyone.
        if (!MayOpen(user, pet))
            return;

        var bags = ent.Owner;
        verbs.Verbs.Add(new EquipmentVerb
        {
            Text = Loc.GetString("cf-saddlebags-open"),
            Icon = Icon,
            Act = () => _storage.OpenStorageUI(bags, user, silent: false),
        });
    }

    /// <summary>
    /// Stock counts what is in another creature's slot as out of reach, which would close the bags' window at once.
    /// Worn by a pet, they are in reach of anyone who could open them.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnAccessible(Entity<CFSaddlebagsComponent> ent, ref AccessibleOverrideEvent args)
    {
        if (args.Handled || WornBy(ent) is not { } pet || !MayOpen(args.User, pet))
            return;

        args.Handled = true;
        args.Accessible = true;
    }

    /// <summary>The pet wearing these saddlebags, if a pet is.</summary>
    public EntityUid? WornBy(EntityUid bags)
    {
        if (!_containers.TryGetContainingContainer((bags, null, null), out var container))
            return null;

        var pet = container.Owner;
        if (!HasComp<CFCompanionComponent>(pet) || !_inventory.TryGetSlotEntity(pet, container.ID, out var worn) || worn != bags)
            return null;

        return pet;
    }

    /// <summary>
    /// Whether <paramref name="user"/> may open the bags <paramref name="pet"/> wears: its owner and its party. Not
    /// everyone who cannot harm it, which with PvP off is every stranger.
    /// </summary>
    public bool MayOpen(EntityUid user, EntityUid pet)
    {
        return user != pet && _factions.GetAlliance(user, pet) == CFAlliance.Party;
    }
}
