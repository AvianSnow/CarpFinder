namespace Content.Shared.CF.Combat;

/// <summary>
/// Nothing breaks this: no Strike, spell or tool gives it Hit Points to lose (<see cref="CFCombatBridgeSystem"/>), and
/// <see cref="CFObjectBreakSystem.Break"/> leaves it standing. The earth round a village's basements has it, so a
/// player who breaks out of a cellar meets earth and never the void.
/// </summary>
[RegisterComponent]
public sealed partial class CFIndestructibleComponent : Component;
