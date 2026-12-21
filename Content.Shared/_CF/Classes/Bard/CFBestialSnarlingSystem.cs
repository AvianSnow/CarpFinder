using System.Linq;
using Content.Shared.ActionBlocker;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Traits;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Classes;

/// <summary>Howl of the Wild. One growl and one skill check for all the enemies in earshot.</summary>
public sealed partial class CFBestialSnarlingSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;

    private static readonly ProtoId<CFTraitPrototype> Animal = "Animal";

    private bool IsAnimal(EntityUid uid)
    {
        if (CompOrNull<CFTraitComponent>(uid)?.HasTrait(Animal) == true)
            return true;
        return TryComp(uid, out CFCompanionComponent? pet) && pet.PetId.Length > 0
            && _prototypes.TryIndex<CFPetPrototype>(pet.PetId, out var type) && type.Kind == CFPetKind.Companion;
    }

    [SubscribeLocalEvent]
    private void OnGrowl(Entity<CFBestialSnarlingComponent> action, ref CFActivityInstantEvent args)
    {
        if (args.Handled)
            return;
        if (_net.IsClient)
        {
            args.Handled = true;
            return;
        }

        var user = args.Performer;
        if (!_blocker.CanSpeak(user) || _conditions.CannotActHostile(user))
            return;

        var now = _timing.CurTime;
        var audience = EnsureComp<CFSnarlingAudienceComponent>(user);
        foreach (var (observer, end) in audience.ImmuneUntil)
        {
            if (end <= now || !Exists(observer))
                audience.ImmuneUntil.Remove(observer);
        }

        var targets = new HashSet<EntityUid>();
        var traits = CompOrNull<CFTraitComponent>(action)?.Traits;
        void Gather(EntityUid source)
        {
            var here = _transform.GetMapCoordinates(source);
            foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(here, CFMelee.MeleeRange))
            {
                if (other.Owner == source || other.Owner == user || targets.Contains(other.Owner)
                    || audience.ImmuneUntil.ContainsKey(other.Owner) || !_mobs.IsAlive(other)
                    || !_factions.CanHarm(user, other) || _conditions.IsCharmedAgainst(user, other)
                    || _conditions.Deafened(other) || _conditions.IsImmuneToTraits(other, traits)
                    || (_transform.GetMapCoordinates(other).Position - here.Position).LengthSquared()
                        > CFMelee.MeleeRange * CFMelee.MeleeRange
                    || !_interaction.InRangeUnobstructed(source, other.Owner, CFMelee.MeleeRange))
                    continue;

                targets.Add(other.Owner);
            }
        }

        Gather(user);
        var pets = EntityQueryEnumerator<CFCompanionComponent>();
        while (pets.MoveNext(out var uid, out var pet))
        {
            if (pet.Summoner == user && !pet.Peaceful && _mobs.IsAlive(uid) && IsAnimal(uid)
                && Transform(uid).MapUid == Transform(user).MapUid)
                Gather(uid);
        }

        // Stable ordering decides which Will DC is used for reactions to the single roll.
        var listeners = targets.Order().ToList();
        var perform = _conditions.PerformanceBeatsNature(user);
        var results = _conditions.RollGroupWill(user, perform ? "Performance" : "Nature", listeners, 0,
            ability: perform ? CFAbility.Charisma : CFAbility.Wisdom);
        if (results.Count == 0)
            return;

        args.Handled = true;
        for (var i = 0; i < results.Count; i++)
        {
            var target = listeners[i];
            audience.ImmuneUntil[target] = now + TimeSpan.FromMinutes(10);
            if (results[i].IsSuccess())
                _conditions.ApplyFrightened(target, IsAnimal(target) ? 2 : 1);
        }
    }
}
