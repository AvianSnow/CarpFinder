using Content.Shared.CF.Modular;
using Content.Shared.CF.MonsterGear;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Crafting;

[Serializable, NetSerializable]
public enum CFWorkbenchUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class CFWorkbenchCraftMessage(ProtoId<CFCraftingRecipePrototype> recipe, bool dailyProject = false) : BoundUserInterfaceMessage
{
    public readonly ProtoId<CFCraftingRecipePrototype> Recipe = recipe;
    public readonly bool DailyProject = dailyProject;
}

/// <summary>
/// One known recipe. <see cref="Blocked"/> is the locale id of why the user cannot attempt it.
/// <see cref="Met"/> says, per requirement in order, whether it lies on the bench.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct CFWorkbenchEntry(
    ProtoId<CFCraftingRecipePrototype> Recipe,
    int Dc,
    bool HasMaterials,
    string? Blocked,
    List<bool> Met,
    bool HasProjectMaterials = false);

/// <summary>Puts a cosmetic piece in a slot of an item on the bench, or empties the slot when <see cref="Part"/> is null.</summary>
[Serializable, NetSerializable]
public sealed class CFWorkbenchModularMessage(
    NetEntity item,
    ProtoId<CFModularSlotPrototype> slot,
    ProtoId<CFModularPartPrototype>? part) : BoundUserInterfaceMessage
{
    public readonly NetEntity Item = item;
    public readonly ProtoId<CFModularSlotPrototype> Slot = slot;
    public readonly ProtoId<CFModularPartPrototype>? Part = part;
}

/// <summary>An item on the bench whose pieces the bench can change.</summary>
[Serializable, NetSerializable]
public readonly record struct CFWorkbenchModularEntry(
    NetEntity Item,
    string Group,
    List<ProtoId<CFModularSlotPrototype>> Slots,
    Dictionary<ProtoId<CFModularSlotPrototype>, ProtoId<CFModularPartPrototype>> Installed);

[Serializable, NetSerializable]
public sealed class CFWorkbenchState(
    List<CFWorkbenchEntry> entries,
    List<CFWorkbenchModularEntry> modular,
    List<NetEntity> onBench,
    CFWorkbenchGearState? gear = null) : BoundUserInterfaceState
{
    /// <summary>The Refine tab, or null at a bench that does not refine.</summary>
    public readonly CFWorkbenchGearState? Gear = gear;

    public readonly List<CFWorkbenchEntry> Entries = entries;
    public readonly List<CFWorkbenchModularEntry> Modular = modular;

    /// <summary>Everything lying on the bench.</summary>
    public readonly List<NetEntity> OnBench = onBench;
}

[Serializable, NetSerializable]
public sealed partial class CFCraftDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public ProtoId<CFCraftingRecipePrototype> Recipe;

    [DataField] public bool DailyProject;

    public override DoAfterEvent Clone() => this;
}
