using Content.Shared.CF.Effects;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Items;

/// <summary>Footwear that catches its wearer: a fall that would hurt does not, once in a while (Winged Sandals).</summary>
[RegisterComponent]
public sealed partial class CFGentleLandingComponent : Component
{
    [DataField]
    public float CooldownSeconds = 600f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Weapons/punchmiss.ogg");

    /// <summary>When it can catch someone again. It stays with the item.</summary>
    [ViewVariables]
    public TimeSpan ReadyAt;
}

public sealed partial class CFGentleLandingSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>Whether what the creature wears on its feet takes the harm out of this fall. Uses it up. Server only.</summary>
    public bool TryCatch(EntityUid faller)
    {
        if (!_inventory.TryGetSlotEntity(faller, "shoes", out var worn)
            || !TryComp(worn, out CFGentleLandingComponent? landing)
            || _timing.CurTime < landing.ReadyAt)
        {
            return false;
        }

        landing.ReadyAt = _timing.CurTime + TimeSpan.FromSeconds(landing.CooldownSeconds);
        _audio.PlayPvs(landing.Sound, faller);
        SpawnAtPosition("CFFillGust", Transform(faller).Coordinates);
        _popup.PopupEntity(Loc.GetString("cf-gentle-landing", ("item", worn.Value)), faller, faller, PopupType.Medium);
        return true;
    }
}
