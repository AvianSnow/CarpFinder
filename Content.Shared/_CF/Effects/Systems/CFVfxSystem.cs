using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared.CF.DamageTypes;
using Content.Shared.CF.Traits;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Effects;

/// <summary>A short-lived magic effect. The client tints its sprite with <see cref="Color"/>.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class CFVfxComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;
}

/// <summary>
/// Sparkles on casters, on those targeted by a save spell, and on anyone healed. Each effect is an entity attached
/// to the creature, so it follows them, and it removes itself when its animation ends.
/// </summary>
public sealed partial class CFVfxSystem : EntitySystem
{
    private static readonly EntProtoId CastEffect = "CFVfxCast";
    private static readonly EntProtoId TargetedEffect = "CFVfxTargeted";
    private static readonly EntProtoId HealingEffect = "CFVfxHealing";

    public static readonly Color HealingColor = Color.FromHex("#70F0A0");
    public static readonly Color ArcaneColor = Color.FromHex("#70C0FF");

    /// <summary>For spells that deal no damage. The first trait a spell has from this list sets its colour.</summary>
    private static readonly (ProtoId<CFTraitPrototype> Trait, Color Color)[] TraitColors =
    {
        ("Healing", HealingColor),
        ("Vitality", HealingColor),
        ("Fear", Color.FromHex("#C050E0")),
        ("Mental", Color.FromHex("#B080FF")),
        ("Emotion", Color.FromHex("#F080C0")),
        ("Sleep", Color.FromHex("#8090F0")),
        ("Illusion", Color.FromHex("#E0A0FF")),
        ("Poison", Color.FromHex("#90D040")),
        ("Curse", Color.FromHex("#905090")),
        ("Void", Color.FromHex("#7050A0")),
        ("Darkness", Color.FromHex("#6050A0")),
        ("Unholy", Color.FromHex("#C03040")),
        ("Holy", Color.FromHex("#FFE080")),
        ("Light", Color.FromHex("#FFF0B0")),
    };

    private static readonly AudioParams SpellAudio = AudioParams.Default.WithVolume(-4f).WithVariation(0.1f);

    private static readonly SoundSpecifier ArcaneSound = new SoundPathSpecifier("/Audio/Magic/blink.ogg", SpellAudio);
    private static readonly SoundSpecifier HealingSound = new SoundPathSpecifier("/Audio/Magic/staff_healing.ogg", SpellAudio);
    private static readonly SoundSpecifier MindSound = new SoundPathSpecifier("/Audio/Magic/staff_change.ogg", SpellAudio);
    private static readonly SoundSpecifier FearSound = new SoundPathSpecifier("/Audio/_CP14/Effects/surprise.ogg", SpellAudio);
    private static readonly SoundSpecifier IllusionSound = new SoundPathSpecifier("/Audio/Magic/staff_animation.ogg", SpellAudio);
    private static readonly SoundSpecifier PoisonSound = new SoundPathSpecifier("/Audio/Animals/snake_hiss.ogg", SpellAudio);
    private static readonly SoundSpecifier DarkSound = new SoundPathSpecifier("/Audio/Magic/ethereal_enter.ogg", SpellAudio);
    private static readonly SoundSpecifier UnholySound = new SoundPathSpecifier("/Audio/Effects/demon_attack1.ogg", SpellAudio);
    private static readonly SoundSpecifier HolySound = new SoundPathSpecifier("/Audio/Effects/holy.ogg", SpellAudio);

    /// <summary>
    /// What a spell that deals no damage sounds like as it is cast. The first trait it has from this list decides.
    /// A spell that deals damage takes the sound of its damage type (<see cref="CFDamageTypePrototype.SpellSound"/>).
    /// </summary>
    private static readonly (ProtoId<CFTraitPrototype> Trait, SoundSpecifier Sound)[] TraitSounds =
    {
        ("Healing", HealingSound),
        ("Vitality", HealingSound),
        ("Fear", FearSound),
        ("Mental", MindSound),
        ("Emotion", MindSound),
        ("Sleep", MindSound),
        ("Illusion", IllusionSound),
        ("Poison", PoisonSound),
        ("Curse", DarkSound),
        ("Void", DarkSound),
        ("Darkness", DarkSound),
        ("Unholy", UnholySound),
        ("Holy", HolySound),
        ("Light", HolySound),
    };

    /// <summary>Two creatures closer than this have no line between them.</summary>
    private const float MinBeamLength = 0.1f;

    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Shows others that this creature has cast the spell, and lets them hear it.</summary>
    public void Cast(EntityUid caster, EntityUid spell)
    {
        Play(caster, CastEffect, SpellColor(spell));
        UseEffect(caster, spell);

        if (_net.IsServer && !TerminatingOrDeleted(caster) && CastSound(spell) is { } sound)
            _audio.PlayPvs(sound, caster);
    }

    /// <summary>
    /// A creature has used an action that is not a spell, such as a monster's screech or ranged attack: what the action
    /// asks for is seen and heard. Its own <see cref="CFSpellSoundComponent.Cast"/> is played from the user and its
    /// <see cref="CFUseVfxComponent"/> put on it. An action with neither does nothing here.
    /// </summary>
    public void Use(EntityUid user, EntityUid action)
    {
        if (!_net.IsServer || TerminatingOrDeleted(user))
            return;

        UseEffect(user, action);

        if (CompOrNull<CFSpellSoundComponent>(action) is { Silent: false, Cast: { } sound })
            _audio.PlayPvs(sound, user);
    }

    private void UseEffect(EntityUid user, EntityUid action)
    {
        if (!_net.IsServer || TerminatingOrDeleted(user) || !TryComp(action, out CFUseVfxComponent? use))
            return;

        SpawnAttachedTo(use.Effect, new EntityCoordinates(user, Vector2.Zero));
    }

    /// <summary>The source has landed on this creature: its <see cref="CFSpellSoundComponent.Impact"/> is heard there.</summary>
    public void Impact(EntityUid source, EntityUid target)
    {
        if (_net.IsServer && !TerminatingOrDeleted(target) && CompOrNull<CFSpellSoundComponent>(source)?.Impact is { } sound)
            _audio.PlayPvs(sound, target);
    }

    /// <summary>The same at a point, for where an area starts.</summary>
    public void Impact(EntityUid source, MapCoordinates where)
    {
        if (!_net.IsServer || where.MapId == MapId.Nullspace || CompOrNull<CFSpellSoundComponent>(source)?.Impact is not { } sound)
            return;

        _audio.PlayPvs(sound, _transform.ToCoordinates(where));
    }

    /// <summary>
    /// What a spell sounds like as it is cast: its own <see cref="CFSpellSoundComponent.Cast"/>, else the sound of
    /// the damage it deals, else of the kind of magic it is. Null for one that is silent.
    /// </summary>
    public SoundSpecifier? CastSound(EntityUid spell)
    {
        if (TryComp(spell, out CFSpellSoundComponent? own))
        {
            if (own.Silent)
                return null;

            if (own.Cast != null)
                return own.Cast;
        }

        if (TryDamageType(spell, out var type))
            return type.SpellSound ?? ArcaneSound;

        var traits = _effects.SourceTraits(spell);
        foreach (var (trait, sound) in TraitSounds)
        {
            if (traits.Contains(trait))
                return sound;
        }

        return ArcaneSound;
    }

    /// <summary>A save spell has been aimed at this creature.</summary>
    public void Targeted(EntityUid target, EntityUid spell)
    {
        Play(target, TargetedEffect, SpellColor(spell));
    }

    public void Healing(EntityUid creature)
    {
        Play(creature, HealingEffect, HealingColor);
    }

    /// <summary>
    /// Draws the source's line from one creature to another, if it has one (<see cref="CFBeamVisualComponent"/>).
    /// The line stays on both of them as they move. <paramref name="link"/> is which line of the cast this is:
    /// each one starts a little after the one before.
    /// </summary>
    public void Beam(EntityUid source, EntityUid from, EntityUid to, int link = 0)
    {
        if (!_net.IsServer || TerminatingOrDeleted(from) || TerminatingOrDeleted(to))
            return;

        SpawnBeam(source, _transform.GetMapCoordinates(from), _transform.GetMapCoordinates(to), link, from, to);
    }

    /// <summary>The same between two points, for a source whose area is a line. It stays where it is.</summary>
    public void Beam(EntityUid source, MapCoordinates start, MapCoordinates end, int link = 0)
    {
        SpawnBeam(source, start, end, link, null, null);
    }

    private void SpawnBeam(EntityUid source, MapCoordinates start, MapCoordinates end, int link, EntityUid? from, EntityUid? to)
    {
        if (!_net.IsServer || !TryComp(source, out CFBeamVisualComponent? visual))
            return;

        var line = end.Position - start.Position;
        var length = line.Length();
        if (start.MapId != end.MapId || length < MinBeamLength)
            return;

        // The sprite runs up and down, which is the way an entity turned to this angle faces.
        var middle = new MapCoordinates(start.Position + line / 2f, start.MapId);
        var spawned = Spawn(visual.Beam, middle, rotation: line.ToWorldAngle());
        var beam = EnsureComp<CFBeamVfxComponent>(spawned);
        beam.Length = length;
        beam.StartsAt = _timing.CurTime + TimeSpan.FromSeconds(visual.ChainDelay * link);
        beam.From = from;
        beam.To = to;
        Dirty(spawned, beam);
    }

    /// <summary>
    /// Keeps each line between the two creatures it joins, so it is sent to whoever is near it. Each client also
    /// places it for itself every frame, from where it sees the two, or a line would trail the player's own
    /// character, which that client shows ahead of the server.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<CFBeamVfxComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var beam, out var xform))
        {
            if (beam.From is not { } from || beam.To is not { } to)
                continue;

            // One of them is gone: the line stays where it last was until it fades.
            if (TerminatingOrDeleted(from) || TerminatingOrDeleted(to))
            {
                beam.From = null;
                beam.To = null;
                Dirty(uid, beam);
                continue;
            }

            var start = _transform.GetMapCoordinates(from);
            var end = _transform.GetMapCoordinates(to);
            var line = end.Position - start.Position;
            var length = line.Length();
            if (start.MapId != end.MapId || start.MapId != xform.MapID || length < MinBeamLength)
                continue;

            if (MathF.Abs(length - beam.Length) < 0.01f
                && (_transform.GetWorldPosition(xform) - (start.Position + line / 2f)).LengthSquared() < 0.0001f)
            {
                continue;
            }

            _transform.SetWorldPositionRotation(uid, start.Position + line / 2f, line.ToWorldAngle(), xform);
            beam.Length = length;
            Dirty(uid, beam);
        }
    }

    /// <summary>The colour of a spell: its damage type if it deals damage, otherwise what kind of magic it is.</summary>
    public Color SpellColor(EntityUid spell)
    {
        if (TryDamageType(spell, out var type))
            return type.Color;

        var traits = _effects.SourceTraits(spell);
        foreach (var (trait, traitColor) in TraitColors)
        {
            if (traits.Contains(trait))
                return traitColor;
        }

        return ArcaneColor;
    }

    /// <summary>The type of damage a source deals, or null when it deals none.</summary>
    public string? DamageType(EntityUid source)
    {
        return TryDamageType(source, out var type) ? type.ID : null;
    }

    /// <summary>The damage a source deals: the first damage effect in its lists.</summary>
    private bool TryDamageType(EntityUid spell, [NotNullWhen(true)] out CFDamageTypePrototype? type)
    {
        type = null;
        return TryComp(spell, out CFDegreeEffectsComponent? lists)
               && (TryDamageType(lists.Effects, out type)
                   || TryDamageType(lists.Landed, out type)
                   || TryDamageType(lists.Failure, out type)
                   || TryDamageType(lists.CriticalFailure, out type)
                   || TryDamageType(lists.Success, out type)
                   || TryDamageType(lists.CriticalSuccess, out type));
    }

    private bool TryDamageType(IEnumerable<CFEffect> effects, [NotNullWhen(true)] out CFDamageTypePrototype? type)
    {
        foreach (var effect in effects)
        {
            if (effect is CFDamageEffect damage && _prototypes.TryIndex<CFDamageTypePrototype>(damage.DamageType, out type))
                return true;
        }

        type = null;
        return false;
    }

    private void Play(EntityUid creature, EntProtoId effect, Color color)
    {
        if (!_net.IsServer || TerminatingOrDeleted(creature))
            return;

        var spawned = SpawnAttachedTo(effect, new EntityCoordinates(creature, Vector2.Zero));
        var vfx = EnsureComp<CFVfxComponent>(spawned);
        vfx.Color = color;
        Dirty(spawned, vfx);
    }
}
