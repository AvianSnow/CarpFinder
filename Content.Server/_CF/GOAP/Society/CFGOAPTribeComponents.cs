using System.Numerics;
using Content.Shared.CF.Cooking;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GOAP.Society;

/// <summary>How a tribe treats a stranger. It is one decision for the whole tribe, made by its leader.</summary>
public enum CFTribeStance : byte
{
    /// <summary>Talking: the tribe stands off and demands food, until its patience runs out.</summary>
    Parley,

    /// <summary>Fighting, as any monster would.</summary>
    Hostile,

    /// <summary>Left alone, because they gave food.</summary>
    Peace,
}

/// <summary>What a tribe remembers about one stranger.</summary>
public sealed class CFTribeStranger
{
    public CFTribeStance Stance;

    /// <summary>The short name the language model knows this one by, such as Adventurer_2. Fixed from the first meeting.</summary>
    public string Label = string.Empty;

    /// <summary>When talking ends and fighting starts.</summary>
    public TimeSpan ParleyUntil;

    /// <summary>When the peace their food bought runs out.</summary>
    public TimeSpan PeaceUntil;

    /// <summary>When the demand is next spoken.</summary>
    public TimeSpan NextDemand;

    /// <summary>They drew blood, or let the tribe's patience run out. Nothing but a gift of food changes its mind now.</summary>
    public bool Settled;

    /// <summary>An animal the tribe met as game: only whoever gathers hunts it, until it draws blood.</summary>
    public bool Game;
}

/// <summary>One thing a tribe member remembers, and who told it, so news is not told back to its teller.</summary>
public readonly record struct CFTribeMemory(string Text, EntityUid? From);

public enum CFWorkOrderKind : byte
{
    /// <summary>Dirt blocks into the chest, for a seedbed. The gatherer's.</summary>
    FetchDirt,

    /// <summary>Logs into the chest, for the fire. The gatherer's.</summary>
    FetchWood,

    /// <summary>A new seedbed beside the others. The builder's.</summary>
    BuildSeedbed,
}

public enum CFWorkOrderState : byte
{
    /// <summary>The leader knows of it and has told nobody yet.</summary>
    Posted,

    /// <summary>The leader told a member, who works on it.</summary>
    Told,
}

/// <summary>
/// Work one member asked the leader for, and the leader gives another. Kept on the tribe, not the leader, so it
/// outlives a leader's death. It is finished by whoever does it telling the leader, or given up after a while.
/// </summary>
public sealed class CFWorkOrder
{
    public CFWorkOrderKind Kind;

    public CFWorkOrderState State;

    /// <summary>Who asked for it, or the leader for an order of its own.</summary>
    public EntityUid? Asker;

    /// <summary>Who was told to do it.</summary>
    public EntityUid? Worker;

    /// <summary>When it was asked for. An order not done within the tribe's <c>OrderTimeout</c> is given up.</summary>
    public TimeSpan Since;
}

/// <summary>What a tribe saw the last time one of its own looked at a seedbed. It knows nothing newer than this.</summary>
public sealed class CFSoilRecord
{
    /// <summary>How much water the crop has, from 0 to 1. A bed with nothing growing counts as wet: there is nothing to water.</summary>
    public float Water;

    public bool Planted;

    /// <summary>There is a crop to pick.</summary>
    public bool Ready;

    public TimeSpan At;
}

/// <summary>
/// What a tribe knows is in one of its stores, from living there. The survey counts it, and whoever puts something
/// in or takes something out keeps the count right in between, so nobody has to open a crate to know what it holds.
/// </summary>
public sealed class CFStoreRecord
{
    /// <summary>Things that can be eaten as they are.</summary>
    public int Food;

    /// <summary>Wheat, flour, dough and the like: food that still wants work.</summary>
    public int Ingredients;

    /// <summary>Coins, potions and other things worth keeping.</summary>
    public int Valuables;

    /// <summary>Logs and coal for the fire. Planks are the builder's, and never burnt.</summary>
    public int Fuel;

    /// <summary>Planks for building, counted plank by plank.</summary>
    public int Planks;

    /// <summary>Dirt blocks for building seedbeds, counted block by block.</summary>
    public int Dirt;

    /// <summary>Seeds for the farmer.</summary>
    public int Seeds;

    /// <summary>
    /// Food that is not ready yet, whether or not it could be eaten as it is: raw meat, wheat, dough, a loaf to slice.
    /// What a cook takes out to work on. Raw meat counts here and in <see cref="Food"/> both.
    /// </summary>
    public int Workable;

    /// <summary>Meals a cook made: served dishes, pie pieces, bread, cooked meat. What a birth is paid in.</summary>
    public int Prepared;

    /// <summary>Empty plates, bowls and pie plates by the dish they take, for the cook to serve into.</summary>
    public Dictionary<CFFoodType, int> Dishware = new();

    /// <summary>Served dishes by kind, so the cook makes what the stores hold fewest of.</summary>
    public Dictionary<CFFoodType, int> Dishes = new();

    /// <summary>How many things carry each tag a recipe can ask for: what the cook can make from this store.</summary>
    public Dictionary<string, int> Tags = new();

    /// <summary>When a member last looked inside, or the survey last counted it.</summary>
    public TimeSpan At;
}

/// <summary>How far along a piece of food is, and so what the next errand with it does.</summary>
public enum CFFoodStage : byte
{
    /// <summary>Not food at all.</summary>
    None,

    /// <summary>Wheat: ground at a mortar into flour.</summary>
    Grind,

    /// <summary>Flour: mixed into water for dough.</summary>
    Mix,

    /// <summary>Dough or raw meat: held over the fire.</summary>
    Cook,

    /// <summary>A loaf: cut into slices with a knife, so it goes round. It can also be eaten whole.</summary>
    Slice,

    /// <summary>Eaten as it is.</summary>
    Ready,
}

/// <summary>What a member keeping the nest found to do.</summary>
public enum CFChoreKind : byte
{
    None,

    /// <summary>The fire is out or nearly through its fuel, and there is something to cook: a log goes in. The cook's.</summary>
    FeedFire,

    /// <summary>A farmer walks to its leader to ask for farmland, or a worker to say its order is done.</summary>
    Report,

    /// <summary>The leader walks to a member to give it an order.</summary>
    TellOrder,

    /// <summary>A gatherer picks up a dirt block, or digs one out of an earth wall, for an order.</summary>
    FetchDirt,

    /// <summary>A gatherer picks up a log, or fells a tree with a hatchet, for an order.</summary>
    FetchWood,

    /// <summary>A builder takes planks and dirt out of a store, and builds a seedbed beside the others.</summary>
    BuildSeedbed,

    /// <summary>The cook puts one ingredient of the dish it means to make into a pot, pan or pie plate.</summary>
    LoadCooker,

    /// <summary>The cook brings water for a soup, in a bucket, and pours it into the pot.</summary>
    FillCooker,

    /// <summary>The cook sets a loaded cooker on the fire.</summary>
    HeatCooker,

    /// <summary>The cook takes a finished dish off the fire, and serves it onto plates or into bowls, or cuts a pie.</summary>
    ServeDish,

    /// <summary>Rubbish near the nest: carried to the edge and thrown out.</summary>
    Rubbish,

    /// <summary>A puddle near the nest: wiped up.</summary>
    Puddle,

    /// <summary>A coin or a potion lying loose, or something in its own hand nobody can use: put in a store.</summary>
    Valuable,
}

/// <summary>
/// A group that lives together: a nest, stores, plots, water, a leader, and what it thinks of strangers. It sits on
/// the encounter spawner, which is already the group's shared memory. An <c>encounter</c> with <c>tribe: true</c>
/// gets one. Every number can be changed in VV.
/// </summary>
[RegisterComponent]
public sealed partial class CFGOAPTribeComponent : Component
{
    /// <summary>Friendly human campers use civilian names and never hunt or demand tribute.</summary>
    [ViewVariables]
    public bool Commoners;

    /// <summary>How far from the nest the tribe's stores, plots, water and fire may be, in tiles.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float NestTiles = 16f;

    /// <summary>
    /// How many times faster than stock its members get hungry and thirsty. Stock takes about three hours to starve,
    /// which is too slow to watch.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float Appetite = 6f;

    /// <summary>A member is hungry or thirsty below this share of full.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float NeedBelow = 0.4f;

    /// <summary>Once it starts eating or drinking, it goes on up to this share of full.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float FullAbove = 0.8f;

    /// <summary>With fewer pieces of food than this in its stores, the tribe counts its stock as low.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public int LowStock = 4;

    /// <summary>A crop with less water than this share of full gets watered.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float DryBelow = 0.35f;

    /// <summary>With less than this left to burn, and nothing waiting in it, the fire is fed.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float LowFuel = 30f;

    /// <summary>How long what was seen at a plot is trusted before someone looks again.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan InspectEvery = TimeSpan.FromSeconds(90);

    /// <summary>How far out a guard walks its ring, as a share of <see cref="NestTiles"/>.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float PatrolShare = 0.4f;

    /// <summary>A member who is no guard fights a hostile this near itself or the community chest, in tiles.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float AlarmTiles = 6f;

    /// <summary>The most seedbeds the farmer asks for, per member.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public int BedsPerMember = 3;

    /// <summary>With fewer logs than this in its stores, the leader sends a gatherer for wood.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public int LowLogs = 3;

    /// <summary>A gatherer sent for wood brings back at least this many logs before it says it is done.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public int WoodWanted = 6;

    /// <summary>An order nobody finished in this long is given up, aloud.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan OrderTimeout = TimeSpan.FromMinutes(3);

    /// <summary>After an order of a kind is given up, it is not asked for again for this long.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan OrderRetry = TimeSpan.FromMinutes(5);

    /// <summary>How long it takes to dig dirt out of an earth wall, or fell a tree, by hand.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan DigTime = TimeSpan.FromSeconds(4);

    /// <summary>How long it takes the builder to build a seedbed.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan BuildTime = TimeSpan.FromSeconds(3);

    /// <summary>What a builder builds when the farmer wants more farmland.</summary>
    [DataField]
    public EntProtoId Seedbed = "CFSeedbed";

    /// <summary>When the community chest holds this many prepared meals, a kobold is born beside it.</summary>
    [DataField]
    public int GrowAt = 10;

    /// <summary>How many prepared meals a birth eats up out of the chest.</summary>
    [DataField]
    public int GrowCost = 10;

    /// <summary>No birth while the tribe has this many living members.</summary>
    [DataField]
    public int MaxMembers = 12;

    /// <summary>The least time between two births.</summary>
    [DataField]
    public TimeSpan GrowEvery = TimeSpan.FromSeconds(60);

    /// <summary>What is born.</summary>
    [DataField]
    public EntProtoId Newborn = "CFKoboldNewborn";

    [ViewVariables]
    public TimeSpan NextGrow;

    /// <summary>The work asked for and not yet done.</summary>
    [ViewVariables]
    public List<CFWorkOrder> Orders = new();

    /// <summary>When each kind of order may next be asked for, after one was given up.</summary>
    public Dictionary<CFWorkOrderKind, TimeSpan> OrderRetryAt = new();

    /// <summary>How long the tribe demands food before it attacks.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan ParleyPatience = TimeSpan.FromSeconds(30);

    /// <summary>How long a gift of food buys peace.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan PeaceTime = TimeSpan.FromMinutes(10);

    /// <summary>The shortest and longest wait between two chats for one member, in seconds.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float ChatMin = 40f;

    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public float ChatMax = 90f;

    /// <summary>Its members never sleep, so the tribe lives on with no player near. See <c>CFGOAPSleepSystem</c>.</summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public bool AlwaysAwake = true;

    /// <summary>The fire the tribe lives round, or where it spawned with no fire near.</summary>
    [ViewVariables]
    public EntityCoordinates? Nest;

    /// <summary>The most skilled member alive, and the eldest of those. It decides how strangers are treated.</summary>
    [ViewVariables]
    public EntityUid? Leader;

    [ViewVariables]
    public List<EntityUid> Stores = new();

    /// <summary>The store nearest the nest: the community chest, where food goes. Null with no store.</summary>
    [ViewVariables]
    public EntityUid? Chest;

    /// <summary>When the leader next tells a member its job.</summary>
    public TimeSpan NextTell;

    /// <summary>Who was alive and who led at the last upkeep, so brain lists are only rebuilt when that changes.</summary>
    public HashSet<EntityUid> Listed = new();

    public EntityUid? ListedLeader;

    /// <summary>The seedbeds (<c>CFSoil</c>) round the nest.</summary>
    [ViewVariables]
    public List<EntityUid> Plots = new();

    [ViewVariables]
    public List<EntityUid> Waters = new();

    [ViewVariables]
    public List<EntityUid> Fires = new();

    /// <summary>Mortars lying round the nest, for grinding wheat.</summary>
    [ViewVariables]
    public List<EntityUid> Mortars = new();

    /// <summary>Pots, pans and pie plates round the nest.</summary>
    [ViewVariables]
    public List<EntityUid> Cookers = new();

    /// <summary>Knives lying round the nest, for slicing a loaf.</summary>
    [ViewVariables]
    public List<EntityUid> Knives = new();

    /// <summary>Survival knives lying round the nest, for butchering what the tribe hunts.</summary>
    [ViewVariables]
    public List<EntityUid> Butchers = new();

    /// <summary>Pieces of food in <see cref="Stores"/> that can be eaten as they are, as far as the tribe knows.</summary>
    [ViewVariables]
    public int FoodStock;

    /// <summary>What each store holds, as far as the tribe knows. See <see cref="CFStoreRecord"/>.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, CFStoreRecord> Stock = new();

    /// <summary>How many questions its members have sent a language model, and how many answers were usable.</summary>
    [ViewVariables]
    public int Questions;

    [ViewVariables]
    public int Answers;

    /// <summary>The last usable answer, as the model wrote it. For looking at in VV.</summary>
    [ViewVariables]
    public string LastAnswer = string.Empty;

    /// <summary>A member with a question that cannot wait, which had to wait for one already out.</summary>
    public EntityUid? UrgentAsker;

    public TimeSpan NextSurvey;

    public TimeSpan NextUpkeep;

    public Dictionary<EntityUid, CFSoilRecord> Soil = new();

    public Dictionary<EntityUid, CFTribeStranger> Strangers = new();

    /// <summary>How many strangers the tribe has met, so each gets a label of its own.</summary>
    public int StrangersMet;

    /// <summary>Who is on their way to what, and until when, so two members do not go for the same thing.</summary>
    public Dictionary<EntityUid, (EntityUid Worker, TimeSpan Until)> Claims = new();
}

/// <summary>
/// A member of a tribe: who it is, what it remembers, and the errand it is on. The step systems serve every creature,
/// so what one is in the middle of is kept here.
/// </summary>
[RegisterComponent]
public sealed partial class CFGOAPSocialComponent : Component
{
    /// <summary>The most things it remembers. Kept small so a question to the language model stays short.</summary>
    public const int MemoryLimit = 3;

    [ViewVariables(VVAccess.ReadWrite)]
    public string Name = string.Empty;

    [ViewVariables(VVAccess.ReadWrite)]
    public string Role = string.Empty;

    /// <summary>What it does for the tribe, since its leader told it. See <see cref="CFTribeJobs"/>.</summary>
    [ViewVariables]
    public CFTribeJob Job;

    /// <summary>A job the leader means to give it, and gives it once it is in earshot.</summary>
    [ViewVariables]
    public CFTribeJob? Promised;

    /// <summary>The last few things it saw or was told, newest last.</summary>
    [ViewVariables]
    public List<CFTribeMemory> Memory = new();

    /// <summary>The last thing a stranger said to it, under the stranger's label, for the model to answer.</summary>
    public string? Heard;

    public TimeSpan HeardAt;

    /// <summary>What the current errand is going to: a plot, a store, a tribemate.</summary>
    [ViewVariables]
    public EntityUid? Errand;

    /// <summary>A thing the errand needs first, such as the bucket or the seed.</summary>
    [ViewVariables]
    public EntityUid? Tool;

    /// <summary>What the errand is working on besides: the loaf being sliced, the plant being clipped for a seed.</summary>
    public EntityUid? Working;

    /// <summary>Whether the errand has done its one irreversible thing yet, such as clipping the plant.</summary>
    public bool Acted;

    /// <summary>What the tidying errand found.</summary>
    [ViewVariables]
    public CFChoreKind Chore;

    /// <summary>When it got to where the errand is, or null while it is still walking.</summary>
    public TimeSpan? ArrivedAt;

    /// <summary>What it is walking up to, and the spot beside it that it picked to stand on.</summary>
    public EntityUid? WalkTarget;

    public System.Numerics.Vector2 WalkPoint;

    public TimeSpan NextChat;

    /// <summary>A line the language model gave it, to say at its next chat or demand.</summary>
    [ViewVariables]
    public string? Line;

    /// <summary>After this the line is stale, and is dropped unsaid.</summary>
    public TimeSpan LineUntil;

    /// <summary>Who the language model said to go to, for sharing or a chat.</summary>
    public EntityUid? Preferred;

    public TimeSpan NextQuestion;

    /// <summary>Who has hurt it. It fights them, whatever its job and wherever they are.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Attackers = new();

    /// <summary>The spot on the nest's ring a guard last walked to. See <c>CFGOAPPatrolStepSystem</c>.</summary>
    [ViewVariables]
    public int PatrolIndex;

    /// <summary>Where the guard is walking now, and until when it stands there once it has arrived.</summary>
    public Vector2? PatrolPoint;

    public TimeSpan? PatrolRestUntil;

    /// <summary>A cook found nothing in the stores to work on, and does not look again until this.</summary>
    public TimeSpan NextIngredientLook;

    /// <summary>The cooker the cook is loading, and the dish it means to make in it.</summary>
    [ViewVariables]
    public EntityUid? Cooker;

    [ViewVariables]
    public ProtoId<CFCookingRecipePrototype>? Dish;

    /// <summary>A builder that has taken two planks and a dirt block out of a store for a seedbed, and not built it yet.</summary>
    [ViewVariables]
    public bool HasBedMaterials;

    /// <summary>When it last took something in, so it is not asked to bite faster than it can chew.</summary>
    public TimeSpan NextBite;
}
