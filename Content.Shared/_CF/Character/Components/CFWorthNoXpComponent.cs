using Robust.Shared.GameStates;

namespace Content.Shared.CF.Character;

/// <summary>
/// Killing this creature gives no XP, though it still counts as slain (kill quests, anything listening for
/// <c>CFCreatureSlainEvent</c>). For creatures players could otherwise breed for XP, such as a kobold tribe's hatchlings.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CFWorthNoXpComponent : Component;
