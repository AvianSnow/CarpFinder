using Content.Server.CF.Airship;
using Content.Server.CF.Character;
using Content.Server.CF.Companions;
using Content.Server.CF.Party;
using Content.Server.CF.Rest;
using Content.Server.CF.Upkeep;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Magic;
using Content.Shared.CF.Party;
using Content.Shared.CF.Shop;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;

namespace Content.Server.CF.GameMaster;

public sealed partial class CFGameMasterSystem
{
    [Dependency] private StationSpawningSystem _stationSpawning = default!;
    [Dependency] private CFCharacterSpawnSystem _spawn = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private CFCompanionSystem _companions = default!;
    [Dependency] private CFPlayerBodySystem _bodies = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly List<(string Slot, EntityUid Item)> _worn = new();
    private readonly List<EntityUid> _held = new();
    private readonly List<EntityUid> _followers = new();

    /// <summary>
    /// Moves the character into a new body of <paramref name="species"/>: that species' default look, with the old
    /// name, age, sex and gender, and the build. Everything worn and held comes along, and so do the player, the party
    /// and what a reset keeps. The old body is deleted once it is empty. When the new body cannot be made, nothing
    /// changes and false is returned.
    /// </summary>
    public bool TrySwapBody(EntityUid old, string species, CFCharacterBuildData build, out EntityUid body)
    {
        return TrySwapBody(old, species, build, out body, out _);
    }

    /// <summary>The same, and how many things the new body could not wear or hold, left at its feet.</summary>
    public bool TrySwapBody(EntityUid old, string species, CFCharacterBuildData build, out EntityUid body, out int leftAtFeet)
    {
        body = old;
        leftAtFeet = 0;
        if (!_prototypes.HasIndex<Content.Shared.Humanoid.Prototypes.SpeciesPrototype>(species))
            return false;

        var looks = CompOrNull<HumanoidProfileComponent>(old);
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species, looks?.Sex)
            .WithName(Name(old))
            .WithAge(looks?.Age ?? 18)
            .WithGender(looks?.Gender ?? Robust.Shared.Enums.Gender.Epicene)
            .WithCFBuild(build);

        EntityUid created;
        try
        {
            created = _stationSpawning.SpawnPlayerMob(Transform(old).Coordinates, null, profile, null);
        }
        catch (Exception e)
        {
            Log.Error($"GM panel: could not make a {species} body for {ToPrettyString(old)}: {e}");
            return false;
        }

        try
        {
            // The gear the build hands out is already on the old body and comes along: give none again.
            EnsureComp<CFRebuildingComponent>(created);
            _spawn.ApplyBuild(created, profile);
            RemComp<CFRebuildingComponent>(created);
        }
        catch (Exception e)
        {
            Del(created);
            Log.Error($"GM panel: could not make a {species} body for {ToPrettyString(old)}: {e}");
            return false;
        }

        _transform.SetLocalRotation(created, Transform(old).LocalRotation);
        leftAtFeet = MoveBelongings(old, created);
        CarryOver(old, created);

        if (_minds.TryGetMind(old, out var mindId, out _))
            _minds.TransferTo(mindId, created);

        // Anything that would not go on the new body is left at its feet, not deleted with the old one.
        _bodies.DropBelongings(old);
        QueueDel(old);

        body = created;
        return true;
    }

    /// <summary>Worn items slot by slot, then what the hands held.</summary>
    private int MoveBelongings(EntityUid old, EntityUid created)
    {
        var left = 0;
        _worn.Clear();
        if (_inventory.TryGetSlots(old, out var slots))
        {
            foreach (var slot in slots)
            {
                if (_inventory.TryGetSlotEntity(old, slot.Name, out var item))
                    _worn.Add((slot.Name, item.Value));
            }
        }

        _held.Clear();
        foreach (var item in _hands.EnumerateHeld(old))
        {
            if (!HasComp<VirtualItemComponent>(item))
                _held.Add(item);
        }

        // Last slot first, so a pocket is emptied before the jumpsuit it hangs on; then first slot first on the
        // new body, so the jumpsuit is there before the pocket.
        for (var i = _worn.Count - 1; i >= 0; i--)
        {
            _inventory.TryUnequip(old, _worn[i].Slot, silent: true, force: true);
        }

        foreach (var (slot, item) in _worn)
        {
            if (!_inventory.TryEquip(created, item, slot, silent: true, force: true))
            {
                _transform.SetCoordinates(item, Transform(created).Coordinates);
                left++;
            }
        }

        foreach (var item in _held)
        {
            _hands.TryDrop(old, item, checkActionBlocker: false, doDropInteraction: false);
            if (!_hands.TryPickupAnyHand(created, item, checkActionBlocker: false, animate: false))
                left++;
        }

        return left;
    }

    /// <summary>What is about the player and not the build: who they are, their party, their followers.</summary>
    private void CarryOver(EntityUid old, EntityUid created)
    {
        EnsureComp<CFPlayerCharacterComponent>(created);
        if (TryComp(old, out CFPlayerBodyComponent? oldBody))
        {
            var newBody = EnsureComp<CFPlayerBodyComponent>(created);
            newBody.Station = oldBody.Station;
            newBody.Job = oldBody.Job;
            newBody.User = oldBody.User;
            newBody.SlotReturned = oldBody.SlotReturned;

            // The job slot belongs to the character, which is not leaving: the old body must not give it back.
            oldBody.SlotReturned = true;
        }

        Copy<CFMagicKnowledgeComponent>(old, created);
        Copy<CFRestCooldownComponent>(old, created);
        Copy<CFReactionOrderComponent>(old, created);
        Copy<CFShopAccessComponent>(old, created);
        Copy<CFCalledAirshipComponent>(old, created);
        Copy<CFPartyInvitesComponent>(old, created);

        // The party as it is, leader and PvP switch included; and the side the job gave (a Villain stays one).
        Copy<CFPartyComponent>(old, created);
        Copy<CFFactionComponent>(old, created);
        Copy<CFHeroPointsComponent>(old, created);

        // A pet follows its master into the new body; the reset that comes next sends away what the new build lacks.
        _followers.Clear();
        var companions = EntityQueryEnumerator<CFCompanionComponent>();
        while (companions.MoveNext(out var uid, out var companion))
        {
            if (companion.Summoner == old)
                _followers.Add(uid);
        }

        foreach (var uid in _followers)
        {
            _companions.Bind(created, uid);
        }

        var thralls = EntityQueryEnumerator<CFThrallComponent>();
        while (thralls.MoveNext(out _, out var thrall))
        {
            if (thrall.Necromancer == old)
                thrall.Necromancer = created;
        }
    }

    private void Copy<T>(EntityUid source, EntityUid target) where T : class, IComponent
    {
        T? component = null;
        if (!TryComp(source, out component))
            return;

        // The new body may have its own from its prototype; the old one's is the player's.
        RemComp<T>(target);
        TryCopyComponent(source, target, ref component, out _);
    }
}
