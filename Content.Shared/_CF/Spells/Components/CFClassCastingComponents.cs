using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Robust.Shared.GameStates;

namespace Content.Shared.CF.Spells;

/// <summary>
/// A Cleric's Divine Font: extra slots for the spells its deity offers. They always sit at the highest rank the Cleric
/// has slots of, and move up with it. Given by <c>CFGrantDivineFont</c>. The spells are the spellbook's
/// <see cref="CFSpellbookComponent.SpareSlotSpells"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFDivineFontComponent : Component
{
    [DataField, AutoNetworkedField]
    public int FontSlots;
}

/// <summary>
/// A Wizard's bonded item. Drain Bonded Item: until <see cref="DrainUntil"/>, one prepared spell already cast today can
/// be cast again without a charge.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFBondedItemComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan DrainUntil;
}

/// <summary>The sustained spells a creature has running, for a client to see. See <see cref="CFSustain"/>.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFSustainedSpellsComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<CFSustainedSpell> Sustaining = new();
}
