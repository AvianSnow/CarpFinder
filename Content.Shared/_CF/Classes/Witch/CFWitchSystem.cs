using Content.Shared.CF.Companions;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Spells;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Classes;

/// <summary>Who a familiar gift goes to.</summary>
public enum CFFamiliarGiftTarget : byte
{
    /// <summary>The most hurt of the Witch and the Witch's allies near the familiar.</summary>
    Ally,

    /// <summary>The nearest enemy to the familiar.</summary>
    Enemy,

    /// <summary>The familiar itself, for something that happens where it stands.</summary>
    Familiar,
}

/// <summary>What a patron's familiar does each time its Witch casts a hex.</summary>
[DataDefinition]
public sealed partial class CFFamiliarGift
{
    [DataField]
    public CFFamiliarGiftTarget Target = CFFamiliarGiftTarget.Ally;

    /// <summary>How near the familiar the creature has to be.</summary>
    [DataField]
    public int RangeFeet = 15;

    [DataField(required: true)]
    public List<CFEffect> Effects = new();
}

/// <summary>
/// A hex caster's state: when the next hex can be cast, and what its familiar does each time one is. A Witch has it from
/// level 1, and anything else that casts a hex gets it with that first hex.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFWitchComponent : Component
{
    /// <summary>What the familiar does when a hex is cast. Server-only.</summary>
    [DataField]
    public List<CFFamiliarGift> Gifts = new();

    /// <summary>No hex can be cast before this time. The HUD greys hexes until then.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan NextHexCast;

    /// <summary>The wait between hexes. One a turn, and a turn is 6 seconds.</summary>
    [DataField]
    public TimeSpan HexCooldown = TimeSpan.FromSeconds(6f);
}

/// <summary>
/// Runs a Witch's familiar gifts when a hex is cast. The rules also give them each time a hex is sustained: here a
/// sustained spell keeps itself going for free, so only the cast counts.
/// </summary>
public sealed partial class CFWitchSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFFactionSystem _factions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>A hex is a spell whose action has <see cref="CFHexSpellComponent"/>.</summary>
    public bool IsHex(EntityUid spell)
    {
        return HasComp<CFHexSpellComponent>(spell);
    }

    /// <summary>
    /// Whether the creature can cast a hex now: it has not cast one in the last 6 seconds. Anyone who has a hex can cast
    /// it, a Witch or not.
    /// </summary>
    public bool HexReady(EntityUid caster)
    {
        return !TryComp<CFWitchComponent>(caster, out var witch) || _timing.CurTime >= witch.NextHexCast;
    }

    /// <summary>A hex was paid for: the next one waits.</summary>
    public void NoteHex(EntityUid caster)
    {
        var witch = EnsureComp<CFWitchComponent>(caster);
        witch.NextHexCast = _timing.CurTime + witch.HexCooldown;
        Dirty(caster, witch);
    }

    [SubscribeLocalEvent]
    private void OnSpellCast(Entity<CFWitchComponent> ent, ref CFSpellCastEvent args)
    {
        if (!IsHex(args.Spell))
            return;

        if (!_net.IsServer || Familiar(ent) is not { } familiar)
            return;

        foreach (var gift in ent.Comp.Gifts)
        {
            if (GiftTarget(ent, familiar, gift) is not { } target)
                continue;

            _effects.Run(gift.Effects, new CFEffectArgs
            {
                User = ent,
                Source = familiar,
                Target = target,
                Position = Transform(target).Coordinates,
            });
        }
    }

    /// <summary>The Witch's living familiar: a companion bound to the Witch that does not fight.</summary>
    public EntityUid? Familiar(EntityUid witch)
    {
        var query = EntityQueryEnumerator<CFCompanionComponent>();
        while (query.MoveNext(out var uid, out var companion))
        {
            if (companion.Summoner == witch && companion.Peaceful && _mobState.IsAlive(uid))
                return uid;
        }

        return null;
    }

    private EntityUid? GiftTarget(EntityUid witch, EntityUid familiar, CFFamiliarGift gift)
    {
        if (gift.Target == CFFamiliarGiftTarget.Familiar)
            return familiar;

        var origin = _transform.GetMapCoordinates(familiar);
        var range = gift.RangeFeet / 5f;
        EntityUid? best = null;
        var bestScore = float.MaxValue;
        foreach (var uid in _lookup.GetEntitiesInRange<Content.Shared.CF.Combat.CFCombatantComponent>(origin, range))
        {
            if (uid.Owner == familiar || !_mobState.IsAlive(uid))
                continue;

            var hostile = uid.Owner != witch && _factions.CanHarm(witch, uid);
            if (hostile != (gift.Target == CFFamiliarGiftTarget.Enemy))
                continue;

            // An ally by how hurt it is, an enemy by how close it is.
            var score = hostile
                ? (_transform.GetMapCoordinates(uid).Position - origin.Position).Length()
                : uid.Comp.CurrentHp / (float) Math.Max(1, uid.Comp.MaxHp);
            if (score >= bestScore)
                continue;

            bestScore = score;
            best = uid;
        }

        return best;
    }
}

/// <summary>Nudge Fate: the next save or skill check the target would just fail gets +1 status, once, within the time.</summary>
public sealed partial class CFNudgeFateEffect : CFEffect
{
    [DataField]
    public float DurationSeconds = 60f;

    public override void Apply(IEntityManager entities, CFEffectArgs args)
    {
        if (args.Target is { } target)
            entities.System<Content.Shared.CF.Combat.CFConditionSystem>().NudgeFate(target, DurationSeconds);
    }
}

/// <summary>
/// Marks a spell action as a hex: one every 6 seconds, and the familiar's gift runs when it is cast. Its <c>cfSpell</c>
/// has the Hex trait as well, and <c>CFWitchTest</c> checks the two agree.
/// </summary>
[RegisterComponent]
public sealed partial class CFHexSpellComponent : Component;
