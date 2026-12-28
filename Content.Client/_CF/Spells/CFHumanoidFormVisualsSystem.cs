using Content.Shared.Body;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Character;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Spells;

[RegisterComponent]
public sealed partial class CFHumanoidLookComponent : Component
{
    public string Ancestry = "";
    public Dictionary<HumanoidVisualLayers, PrototypeLayerData> Original = new();
}

/// <summary>Use the lobby doll's body art. Clothes, handheld items, hair and the player's identity stay in place.</summary>
public sealed partial class CFHumanoidFormVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedVisualBodySystem _visuals = default!;
    [Dependency] private AppearanceSystem _appearance = default!;

    private static readonly HumanoidVisualLayers[] Parts =
    {
        HumanoidVisualLayers.Chest, HumanoidVisualLayers.Head, HumanoidVisualLayers.Groin,
        HumanoidVisualLayers.RArm, HumanoidVisualLayers.LArm, HumanoidVisualLayers.RHand, HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.RLeg, HumanoidVisualLayers.LLeg, HumanoidVisualLayers.RFoot, HumanoidVisualLayers.LFoot,
        HumanoidVisualLayers.Snout, HumanoidVisualLayers.Tail, HumanoidVisualLayers.Wings,
    };

    public override void Initialize()
    {
        base.Initialize();
        // Organs draw themselves through the appearance queue. The body has to be drawn before its look is kept.
        UpdatesAfter.Add(typeof(AppearanceSystem));
    }

    public static ProtoId<SpeciesPrototype> BodySpecies(CFAncestryPrototype ancestry)
    {
        // The default Elf and Goblin use a tinted human base. Both have a distinct body in the builder.
        return ancestry.ID switch
        {
            "Elf" => "CF-Elf-Pointed",
            "Goblin" => "CF-Goblin-Green",
            _ => ancestry.Species,
        };
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<CFHumanoidFormComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var form, out var sprite))
        {
            if (TryComp(uid, out CFHumanoidLookComponent? prior))
            {
                if (prior.Ancestry == form.Ancestry.Id)
                    continue;
                Restore(uid, prior);
            }

            var species = BodySpecies(_prototypes.Index(form.Ancestry));
            var doll = Spawn(_prototypes.Index(species).DollPrototype);
            try
            {
                _visuals.ApplyProfileTo(doll, HumanoidCharacterProfile.DefaultWithSpecies(species, CompOrNull<HumanoidProfileComponent>(uid)?.Sex));
                DrawNow(doll);
                var look = EnsureComp<CFHumanoidLookComponent>(uid);
                look.Ancestry = form.Ancestry.Id;
                foreach (var part in Parts)
                {
                    if (!_sprites.LayerMapTryGet((uid, sprite), part, out var at, false)
                        || !_sprites.TryGetLayer((uid, sprite), at, out var current, false))
                        continue;

                    var original = current.ToPrototypeData();
                    look.Original.Add(part, original);
                    if (!_sprites.LayerMapTryGet(doll, part, out var src, false)
                        || !_sprites.TryGetLayer(doll, src, out var replacement, false)
                        || replacement.ToPrototypeData() is not { State: not null } data)
                    {
                        _sprites.LayerSetVisible(current, false);
                        continue;
                    }
                    _sprites.LayerSetData(current, data);
                }
            }
            finally
            {
                QueueDel(doll);
            }
        }
    }

    /// <summary>Puts the organs' looks on the body at once, where they would otherwise wait for the next frame.</summary>
    private void DrawNow(EntityUid body)
    {
        if (CompOrNull<BodyComponent>(body)?.Organs is not { } organs)
            return;

        foreach (var organ in organs.ContainedEntities)
        {
            if (HasComp<VisualOrganComponent>(organ))
                _appearance.OnChangeData(organ, null);
        }
    }

    private void Restore(EntityUid uid, CFHumanoidLookComponent look)
    {
        if (TryComp(uid, out SpriteComponent? sprite))
        {
            foreach (var (part, data) in look.Original)
            {
                if (_sprites.LayerMapTryGet((uid, sprite), part, out var at, false))
                    _sprites.LayerSetData((uid, sprite), at, data);
            }
        }
        look.Original.Clear();
    }

    [SubscribeLocalEvent]
    private void OnEnded(Entity<CFHumanoidFormComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp(ent, out CFHumanoidLookComponent? look))
            return;

        Restore(ent, look);
        RemComp<CFHumanoidLookComponent>(ent);
    }
}
