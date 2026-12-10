namespace Content.Server.CF.Phylactery;

/// <summary>One class's vault as the database holds it. Coins are in copper, and both times are UTC.</summary>
public sealed record CFPhylacteryVaultRecord(
    string ClassId,
    long Xp,
    long Copper,
    DateTime LastTimerResetUtc,
    DateTime LastDecayProcessedUtc);

/// <summary>What came out of a vault, and the vaults the player has left.</summary>
public sealed record CFPhylacteryWithdrawal(long Xp, long Copper, List<CFPhylacteryVaultRecord> Vaults);
