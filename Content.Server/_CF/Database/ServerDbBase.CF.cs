using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.CF.Phylactery;
using Content.Shared.CF.Phylactery;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

/// <summary>
/// CarpFinder's own database work: Phylactery vaults. Every method here reads the player's vaults, takes the decay
/// they owe, makes its change and saves, all on one connection, so no two steps of it can come apart.
/// </summary>
public abstract partial class ServerDbBase
{
    /// <summary>A player's vaults, after the decay they owe by <paramref name="nowUtc"/>.</summary>
    public async Task<List<CFPhylacteryVaultRecord>> CFGetPhylacteryVaults(Guid user, DateTime nowUtc, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var vaults = await LoadPhylacteryVaults(db.DbContext, user, nowUtc, cancel);
        await db.DbContext.SaveChangesAsync(cancel);
        return ToRecords(vaults);
    }

    /// <summary>
    /// Adds to the vault of one class, making it if the player has none. The amounts are what goes in, after any fee.
    /// A vault that was empty starts its countdown now; one that held something keeps the countdown it had, and the
    /// rate Soul Decay had reached.
    /// </summary>
    public async Task<List<CFPhylacteryVaultRecord>> CFDepositPhylactery(Guid user, string classId, long xp, long copper, DateTime nowUtc)
    {
        await using var db = await GetDb();

        var vaults = await LoadPhylacteryVaults(db.DbContext, user, nowUtc, default);
        var vault = vaults.FirstOrDefault(v => v.ClassId == classId);
        if (vault == null)
        {
            vault = new CFPhylacteryVault
            {
                UserId = user,
                ClassId = classId,
                LastTimerResetUtc = nowUtc,
                LastDecayProcessedUtc = nowUtc,
            };

            db.DbContext.CFPhylacteryVault.Add(vault);
            vaults.Add(vault);
        }

        vault.StoredXp += Math.Max(0, xp);
        vault.StoredGold += Math.Max(0, copper);
        await db.DbContext.SaveChangesAsync();
        return ToRecords(vaults);
    }

    /// <summary>Empties the vault of one class and says what was in it, after the decay it owed.</summary>
    public async Task<CFPhylacteryWithdrawal> CFWithdrawPhylactery(Guid user, string classId, DateTime nowUtc)
    {
        await using var db = await GetDb();

        var vaults = await LoadPhylacteryVaults(db.DbContext, user, nowUtc, default);
        var vault = vaults.FirstOrDefault(v => v.ClassId == classId);
        long xp = 0;
        long copper = 0;
        if (vault != null)
        {
            xp = vault.StoredXp;
            copper = vault.StoredGold;
            db.DbContext.CFPhylacteryVault.Remove(vault);
            vaults.Remove(vault);
        }

        await db.DbContext.SaveChangesAsync();
        return new CFPhylacteryWithdrawal(xp, copper, ToRecords(vaults));
    }

    /// <summary>
    /// Starts the countdown of one class's vault over, and Soul Decay back at its first step. What it already owed is
    /// taken first, and is not given back.
    /// </summary>
    public async Task<List<CFPhylacteryVaultRecord>> CFRestorePhylacteryTimer(Guid user, string classId, DateTime nowUtc)
    {
        await using var db = await GetDb();

        var vaults = await LoadPhylacteryVaults(db.DbContext, user, nowUtc, default);
        if (vaults.FirstOrDefault(v => v.ClassId == classId) is { } vault)
        {
            vault.LastTimerResetUtc = nowUtc;
            vault.LastDecayProcessedUtc = nowUtc;
        }

        await db.DbContext.SaveChangesAsync();
        return ToRecords(vaults);
    }

    /// <summary>
    /// The player's vaults, tracked, with the decay they owe taken. One that has wasted away to nothing is removed.
    /// The caller saves.
    /// </summary>
    private static async Task<List<CFPhylacteryVault>> LoadPhylacteryVaults(
        ServerDbContext context,
        Guid user,
        DateTime nowUtc,
        CancellationToken cancel)
    {
        var vaults = await context.CFPhylacteryVault
            .Where(v => v.UserId == user)
            .ToListAsync(cancel);

        for (var i = vaults.Count - 1; i >= 0; i--)
        {
            var vault = vaults[i];
            var xp = vault.StoredXp;
            var copper = vault.StoredGold;

            // SQLite hands a time back with no kind. Everything stored here is UTC.
            var processed = DateTime.SpecifyKind(vault.LastDecayProcessedUtc, DateTimeKind.Utc);
            var reset = DateTime.SpecifyKind(vault.LastTimerResetUtc, DateTimeKind.Utc);
            if (CFPhylacteryRules.ApplyLazyDecay(ref xp, ref copper, ref processed, reset, nowUtc))
            {
                vault.StoredXp = xp;
                vault.StoredGold = copper;
                vault.LastDecayProcessedUtc = processed;
            }

            if (vault.StoredXp > 0 || vault.StoredGold > 0)
                continue;

            context.CFPhylacteryVault.Remove(vault);
            vaults.RemoveAt(i);
        }

        return vaults;
    }

    private static List<CFPhylacteryVaultRecord> ToRecords(List<CFPhylacteryVault> vaults)
    {
        var records = new List<CFPhylacteryVaultRecord>();
        foreach (var vault in vaults)
        {
            records.Add(new CFPhylacteryVaultRecord(
                vault.ClassId,
                vault.StoredXp,
                vault.StoredGold,
                DateTime.SpecifyKind(vault.LastTimerResetUtc, DateTimeKind.Utc),
                DateTime.SpecifyKind(vault.LastDecayProcessedUtc, DateTimeKind.Utc)));
        }

        records.Sort((a, b) => string.CompareOrdinal(a.ClassId, b.ClassId));
        return records;
    }
}
