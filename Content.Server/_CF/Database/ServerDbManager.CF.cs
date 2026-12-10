using System.Threading;
using System.Threading.Tasks;
using Content.Server.CF.Phylactery;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    #region Phylactery

    /// <summary>A player's Phylactery vaults, one for each class, after the decay they owe.</summary>
    Task<List<CFPhylacteryVaultRecord>> CFGetPhylacteryVaults(Guid user, DateTime nowUtc, CancellationToken cancel = default);

    /// <summary>Adds XP and copper to the vault of one class. The amounts are what goes in, after any fee.</summary>
    Task<List<CFPhylacteryVaultRecord>> CFDepositPhylactery(Guid user, string classId, long xp, long copper, DateTime nowUtc);

    /// <summary>Empties the vault of one class and says what was in it.</summary>
    Task<CFPhylacteryWithdrawal> CFWithdrawPhylactery(Guid user, string classId, DateTime nowUtc);

    /// <summary>Starts the decay countdown of one class's vault over.</summary>
    Task<List<CFPhylacteryVaultRecord>> CFRestorePhylacteryTimer(Guid user, string classId, DateTime nowUtc);

    #endregion
}

public sealed partial class ServerDbManager
{
    public Task<List<CFPhylacteryVaultRecord>> CFGetPhylacteryVaults(Guid user, DateTime nowUtc, CancellationToken cancel = default)
    {
        // It reads, and also writes the decay it found owing.
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.CFGetPhylacteryVaults(user, nowUtc, cancel));
    }

    public Task<List<CFPhylacteryVaultRecord>> CFDepositPhylactery(Guid user, string classId, long xp, long copper, DateTime nowUtc)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.CFDepositPhylactery(user, classId, xp, copper, nowUtc));
    }

    public Task<CFPhylacteryWithdrawal> CFWithdrawPhylactery(Guid user, string classId, DateTime nowUtc)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.CFWithdrawPhylactery(user, classId, nowUtc));
    }

    public Task<List<CFPhylacteryVaultRecord>> CFRestorePhylacteryTimer(Guid user, string classId, DateTime nowUtc)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.CFRestorePhylacteryTimer(user, classId, nowUtc));
    }
}
