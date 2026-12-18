namespace Content.Server.CF.GOAP.Society;

/// <summary>What a tribe member does for its tribe. Its leader gives it one, and it does that job's work and no other.</summary>
public enum CFTribeJob : byte
{
    /// <summary>No job yet, or the leader in a tribe with every job filled: only what every member does.</summary>
    None,

    /// <summary>Walks the nest's edge, and goes for a hostile wherever it sees one.</summary>
    Guard,

    /// <summary>Tends the plots and carries what it picks to the stores.</summary>
    Farmer,

    /// <summary>Works what is in the stores into food, puts it back, and feeds the fire.</summary>
    Cook,

    /// <summary>Hunts, butchers, and carries the meat to the stores.</summary>
    Gatherer,

    /// <summary>Keeps the nest: rubbish, puddles, valuables and the fire.</summary>
    Builder,
}

/// <summary>
/// The rules of a tribe's jobs, with no game in them: which goals and actions a job puts on a brain, which job a new
/// member gets, and which job gives a member up when the tribe has nobody to bring food. <c>CFGOAPTribeSystem</c>
/// applies them.
/// </summary>
public static class CFTribeJobs
{
    /// <summary>The order jobs are filled in: food first, the patrol last.</summary>
    public static readonly CFTribeJob[] Order =
    {
        CFTribeJob.Farmer, CFTribeJob.Cook, CFTribeJob.Gatherer, CFTribeJob.Builder, CFTribeJob.Guard,
    };

    /// <summary>
    /// What every member wants, whatever its job: to talk a stranger down, to eat and drink, to share, to chat, and to
    /// see to its chores. Which chores are its own is up to its job (<c>CFGOAPSocietySensorSystem.TryFindChore</c>):
    /// every member clears its own hands and works on an order it was given, the cook feeds the fire, the builder
    /// tidies the nest, the farmer asks for farmland and the leader gives out orders.
    /// </summary>
    public static readonly string[] CommonGoals = { "Parley", "Drink", "Eat", "ShareFood", "Socialize", "KeepNest" };

    /// <summary>
    /// What every member can do. Picking food up and working it are here because a hungry member does both for its
    /// own meal: which of them a plan to stock the stores may use is each job's own list.
    /// </summary>
    public static readonly string[] CommonActions =
    {
        "Parley", "Drink", "Eat", "TakeStoredFood", "PickUpFood", "PrepareFood", "GiveFood", "Chat", "KeepNest",
    };

    private static readonly string[] Nothing = { };

    private static readonly string[] FarmerGoals = { "TendCrops", "StockFood" };
    // Those who carry food home fill their packs while more lies about, then empty them at a store.
    private static readonly string[] FarmerActions = { "InspectSoil", "WaterSoil", "PlantSeed", "Harvest", "DeliverFood", "StowFood", "UnloadPack" };

    private static readonly string[] CookGoals = { "StockFood" };
    private static readonly string[] CookActions = { "TakeIngredient", "StoreFood" };

    private static readonly string[] GathererGoals = { "StockFood" };
    private static readonly string[] GathererActions = { "DeliverFood", "StowFood", "UnloadPack" };

    private static readonly string[] BuilderGoals = { };
    private static readonly string[] BuilderActions = { };

    private static readonly string[] GuardActions = { "Patrol" };

    private static readonly HashSet<string> Goalset = Every(CommonGoals, Goals);
    private static readonly HashSet<string> Actionset = Every(CommonActions, Actions);

    /// <summary>Every tribe goal there is, the common ones included. A brain's other goals are never the tribe's to change.</summary>
    public static IReadOnlySet<string> AllGoals => Goalset;

    /// <summary>Every tribe action there is, the common ones included.</summary>
    public static IReadOnlySet<string> AllActions => Actionset;

    /// <summary>The goals a job adds to what every member wants.</summary>
    public static IReadOnlyList<string> Goals(CFTribeJob job)
    {
        return job switch
        {
            CFTribeJob.Farmer => FarmerGoals,
            CFTribeJob.Cook => CookGoals,
            CFTribeJob.Gatherer => GathererGoals,
            CFTribeJob.Builder => BuilderGoals,
            _ => Nothing,
        };
    }

    /// <summary>The actions a job adds to what every member can do.</summary>
    public static IReadOnlyList<string> Actions(CFTribeJob job)
    {
        return job switch
        {
            CFTribeJob.Farmer => FarmerActions,
            CFTribeJob.Cook => CookActions,
            CFTribeJob.Gatherer => GathererActions,
            CFTribeJob.Builder => BuilderActions,
            CFTribeJob.Guard => GuardActions,
            _ => Nothing,
        };
    }

    /// <summary>
    /// The job a member with none gets: the first that nobody holds, and in a tribe with every job filled, whoever
    /// brings food when the stores are short of it, or else one more guard.
    /// </summary>
    public static CFTribeJob Pick(IReadOnlyDictionary<CFTribeJob, int> held, bool ingredientsLow)
    {
        foreach (var job in Order)
        {
            if (Count(held, job) == 0)
                return job;
        }

        if (!ingredientsLow)
            return CFTribeJob.Guard;

        return Count(held, CFTribeJob.Gatherer) < Count(held, CFTribeJob.Farmer) ? CFTribeJob.Gatherer : CFTribeJob.Farmer;
    }

    /// <summary>
    /// The job a member is taken from when nobody farms, cooks or gathers: a guard before a builder. Null when the
    /// tribe has neither to give.
    /// </summary>
    public static CFTribeJob? Spare(IReadOnlyDictionary<CFTribeJob, int> held)
    {
        if (Count(held, CFTribeJob.Guard) > 0)
            return CFTribeJob.Guard;

        if (Count(held, CFTribeJob.Builder) > 0)
            return CFTribeJob.Builder;

        return null;
    }

    private static int Count(IReadOnlyDictionary<CFTribeJob, int> held, CFTribeJob job)
    {
        return held.TryGetValue(job, out var count) ? count : 0;
    }

    private static HashSet<string> Every(string[] common, Func<CFTribeJob, IReadOnlyList<string>> of)
    {
        var all = new HashSet<string>(common);
        foreach (var job in Order)
        {
            foreach (var id in of(job))
            {
                all.Add(id);
            }
        }

        return all;
    }
}
