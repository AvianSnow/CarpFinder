using Content.Shared.CF.Character;
using Content.Shared.CF.Preferences;
using Content.Shared.Clothing;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Shop;

/// <summary>
/// What a character bought in the lobby is one loadout, whatever job they join as. Stock keeps a loadout per job
/// (<c>Job</c> + job id), which was an Equipment button on every job row until 6 December 2026.
/// </summary>
public static class CFLoadouts
{
    /// <summary>The one <c>roleLoadout</c> every CarpFinder job uses.</summary>
    public const string Role = "CFAdventuringGear";

    private const string OldRolePrefix = "JobCF";
    private const string NewJob = "CFAdventurer";

    /// <summary>The four adventurer jobs that became <see cref="NewJob"/>.</summary>
    private static readonly string[] OldJobs = { "CFAlpha", "CFBeta", "CFCharlie", "CFDelta" };

    /// <summary>The role loadout a job spawns with: the shared one for a job the builder lists, stock's own otherwise.</summary>
    public static string RoleFor(string? jobId, IPrototypeManager prototypes)
    {
        if (jobId != null)
        {
            foreach (var group in prototypes.EnumeratePrototypes<CFJobGroupPrototype>())
            {
                if (group.Roles.Contains(jobId))
                    return Role;
            }
        }

        return LoadoutSystem.GetJobPrototype(jobId);
    }

    /// <summary>
    /// Brings a character saved before the change up to date: the four adventurer jobs become Adventurer, and the gear
    /// bought for the favourite job (else for the job with the most gear) becomes the shared loadout, with its extra copies.
    /// </summary>
    public static void Migrate(
        Dictionary<ProtoId<JobPrototype>, JobPriority> jobs,
        Dictionary<string, RoleLoadout> loadouts,
        CFCharacterBuildData build)
    {
        // Which old job the player liked best, before the ids go.
        string? favourite = null;
        var best = JobPriority.Never;
        foreach (var (job, priority) in jobs)
        {
            if (priority > best && job.Id.StartsWith("CF", StringComparison.Ordinal))
            {
                best = priority;
                favourite = job.Id;
            }
        }

        var moved = JobPriority.Never;
        foreach (var old in OldJobs)
        {
            if (!jobs.Remove(old, out var priority))
                continue;

            if (priority > moved)
                moved = priority;
        }

        if (moved != JobPriority.Never
            && (!jobs.TryGetValue(NewJob, out var current) || current < moved))
        {
            jobs[NewJob] = moved;
        }

        var oldRoles = new List<string>();
        foreach (var key in loadouts.Keys)
        {
            if (key.StartsWith(OldRolePrefix, StringComparison.Ordinal))
                oldRoles.Add(key);
        }

        if (oldRoles.Count == 0)
            return;

        if (!loadouts.ContainsKey(Role))
        {
            var chosen = favourite == null ? null : LoadoutSystem.GetJobPrototype(favourite);
            if (chosen == null || !loadouts.ContainsKey(chosen))
            {
                chosen = null;
                var most = -1;
                foreach (var key in oldRoles)
                {
                    var count = 0;
                    foreach (var picks in loadouts[key].SelectedLoadouts.Values)
                    {
                        count += picks.Count;
                    }

                    if (count <= most)
                        continue;

                    most = count;
                    chosen = key;
                }
            }

            if (chosen != null)
            {
                var role = loadouts[chosen];
                role.Role = Role;
                loadouts[Role] = role;

                var prefix = chosen + "/";
                var copies = new Dictionary<string, int>();
                foreach (var (key, count) in build.LoadoutCopies)
                {
                    if (key.StartsWith(prefix, StringComparison.Ordinal))
                        copies[key[prefix.Length..]] = count;
                }

                build.LoadoutCopies = copies;
            }
        }

        foreach (var key in oldRoles)
        {
            loadouts.Remove(key);
        }

        // Copies of a job that was not kept.
        var stale = new List<string>();
        foreach (var key in build.LoadoutCopies.Keys)
        {
            if (key.Contains('/'))
                stale.Add(key);
        }

        foreach (var key in stale)
        {
            build.LoadoutCopies.Remove(key);
        }
    }
}
