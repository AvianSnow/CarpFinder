// After CP14's CP14ClientModularCraftSystem (crystall-punk-14), which drew modular items from their parts.

using Content.Client.Clothing;
using Content.Client.Items.Systems;
using Content.Shared.CF.Modular;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client.CF.Modular;

/// <summary>Draws an item's cosmetic pieces over its icon, in hand and worn.</summary>
public sealed partial class CFClientModularSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private ItemSystem _item = default!;

    private static readonly Dictionary<string, string> SlotStates = new()
    {
        { "outerClothing", "OUTERCLOTHING" },
        { "back", "BACKPACK" },
        { "belt", "BELT" },
        { "neck", "NECK" },
        { "head", "HELMET" },
    };

    [SubscribeLocalEvent]
    private void OnAfterState(Entity<CFModularComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Redraw(ent);
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFModularComponent> ent, ref ComponentStartup args)
    {
        Redraw(ent);
    }

    private void Redraw(Entity<CFModularComponent> ent)
    {
        UpdateIcon(ent);
        _item.VisualsChanged(ent);
    }

    private bool HasState(ResPath rsiPath, string state)
    {
        return _cache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / rsiPath, out var rsi)
               && rsi.RSI.TryGetState(state, out _);
    }

    private IEnumerable<(ProtoId<CFModularSlotPrototype> Slot, CFModularPartPrototype Part)> Parts(CFModularComponent comp)
    {
        foreach (var slot in comp.Slots)
        {
            if (comp.Installed.TryGetValue(slot, out var id) && _prototypes.TryIndex(id, out var part))
                yield return (slot, part);
        }
    }

    private void UpdateIcon(Entity<CFModularComponent> ent)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        Entity<SpriteComponent?> target = (ent.Owner, sprite);
        foreach (var key in ent.Comp.RevealedLayers)
        {
            _sprite.RemoveLayer(target, key, false);
        }

        ent.Comp.RevealedLayers.Clear();

        foreach (var (slot, part) in Parts(ent.Comp))
        {
            var layers = part.IconSprite;
            if (layers == null && part.RsiPath is { } rsi && HasState(rsi, part.IconState))
                layers = new List<PrototypeLayerData> { new() { RsiPath = rsi.ToString(), State = part.IconState, Color = part.Color } };

            if (layers == null)
                continue;

            for (var i = 0; i < layers.Count; i++)
            {
                var key = $"cf-modular-icon-{slot}-{i}";
                var index = _sprite.AddLayer(target, layers[i], null);
                _sprite.LayerMapSet(target, key, index);
                ent.Comp.RevealedLayers.Add(key);
            }
        }
    }

    // After the item's own layers, so the pieces are drawn over them.
    [SubscribeLocalEvent(after: [typeof(ItemSystem)])]
    private void OnGetInhandVisuals(Entity<CFModularComponent> ent, ref GetInhandVisualsEvent args)
    {
        if (!TryComp(ent, out ItemComponent? item))
            return;

        var wielded = item.HeldPrefix == "wielded";
        var hand = args.Location.ToString().ToLowerInvariant();

        foreach (var (slot, part) in Parts(ent.Comp))
        {
            var visuals = wielded ? part.WieldedInhandVisuals : part.InhandVisuals;
            if (visuals != null && visuals.TryGetValue(args.Location, out var layers))
            {
                for (var i = 0; i < layers.Count; i++)
                {
                    args.Layers.Add(($"cf-modular-inhand-{hand}-{slot}-{i}", layers[i]));
                }

                continue;
            }

            var state = wielded ? $"wielded-inhand-{hand}" : $"inhand-{hand}";
            if (part.RsiPath is { } rsi && HasState(rsi, state))
            {
                args.Layers.Add(($"cf-modular-inhand-{hand}-{slot}",
                    new PrototypeLayerData { RsiPath = rsi.ToString(), State = state, Color = part.Color }));
            }
        }
    }

    // After the clothing's own layers, so the pieces are drawn over the armor.
    [SubscribeLocalEvent(after: [typeof(ClientClothingSystem)])]
    private void OnGetEquipmentVisuals(Entity<CFModularComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        foreach (var (slot, part) in Parts(ent.Comp))
        {
            if (part.ClothingVisuals != null && part.ClothingVisuals.TryGetValue(args.Slot, out var layers))
            {
                for (var i = 0; i < layers.Count; i++)
                {
                    args.Layers.Add(($"cf-modular-worn-{args.Slot}-{slot}-{i}", layers[i]));
                }

                continue;
            }

            var state = part.EquippedState
                        ?? $"equipped-{SlotStates.GetValueOrDefault(args.Slot, args.Slot.ToUpperInvariant())}";
            if (part.RsiPath is { } rsi && HasState(rsi, state))
            {
                args.Layers.Add(($"cf-modular-worn-{args.Slot}-{slot}",
                    new PrototypeLayerData { RsiPath = rsi.ToString(), State = state, Color = part.Color }));
            }
        }
    }
}
