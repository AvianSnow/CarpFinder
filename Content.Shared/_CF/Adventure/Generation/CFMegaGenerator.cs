using System;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// A mega dungeon: several sites built one after another in a line on the ground, each joined to the next by a link the
/// party walks through, such as a village and a road to a forest, then the depths under the last of them, one site on
/// each level below, such as a cave, a crypt and a boss's lair, joined by stairs. The first stage faces where the party
/// comes from, and each stage after it lies further along the same way. The server builds each stage as it would build
/// that site alone, then carves the links between them. The depths are built only on a voyage world, which has levels
/// below for them.
/// </summary>
public sealed partial class CFMegaGenerator : CFSiteGenerator
{
    /// <summary>The sites in the order the party walks them. The core goes at the deepest point of the last.</summary>
    [DataField(required: true)]
    public List<CFMegaStage> Stages = new();

    /// <summary>
    /// The sites below the ground, from the first level down, each on a level of earth of its own and centred under the
    /// last stage's middle. A stair joins each to the one above, and a cave's mouth on the last stage goes down to the
    /// first. The core goes at the deepest point of the last.
    /// </summary>
    [DataField]
    public List<CFMegaDepth> Depths = new();

    /// <summary>
    /// The ground the stages cover when the first is built round <paramref name="middle"/> and the line runs along
    /// <paramref name="axis"/> (a unit step along one axis): from the first stage's near edge to the last's far edge,
    /// a stage's reach wide either side. A little over, never under, so ground laid over it holds the whole run.
    /// </summary>
    public Box2i Footprint(Vector2i middle, Vector2i axis)
    {
        if (Stages.Count == 0)
            return new Box2i(middle, middle);

        var side = new Vector2i(-axis.Y, axis.X);
        // Each later stage is centred across the line on the exit of the one before, which can lie up to that stage's
        // reach off its middle. So the worst case is every reach added together.
        var wide = 0;
        foreach (var stage in Stages)
        {
            wide += stage.Reach;
        }

        // The first stage's middle is at 0 along the line. Each later one sits a gap and its reach past the one before.
        var near = -Stages[0].Reach;
        var far = Stages[0].Reach;
        for (var i = 1; i < Stages.Count; i++)
        {
            far += Stages[i].Gap + 2 * Stages[i].Reach;
        }

        const int margin = 4;
        var a = middle + axis * (near - margin) + side * (-wide - margin);
        var b = middle + axis * (far + margin) + side * (wide + margin);
        return new Box2i(Vector2i.ComponentMin(a, b), Vector2i.ComponentMax(a, b) + Vector2i.One);
    }

    /// <summary>The road between two open stages.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> RoadFloor = "CFFloorDirt";

    /// <summary>A mineshaft's floor, and the rock heaped round it as a hill it is dug into.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> ShaftFloor = "CFFloorDirt";

    [DataField]
    public EntProtoId ShaftWall = "CFWallStone";

    /// <summary>How thick the hill of rock round a mineshaft is, in tiles.</summary>
    [DataField]
    public int HillThickness = 3;

    /// <summary>Timber set into both of the shaft's walls every few tiles, and some of it broken.</summary>
    [DataField]
    public EntProtoId? Shoring = "CFMineShoring";

    [DataField]
    public EntProtoId? BrokenShoring = "CFMineShoringBroken";

    [DataField]
    public int ShoringEvery = 5;

    [DataField]
    public float BrokenShoringChance = 0.3f;

    /// <summary>Ore in the rock round a mineshaft.</summary>
    [DataField]
    public List<EntProtoId> ShaftOre = new();

    [DataField]
    public float ShaftOreChance = 0.08f;

    /// <summary>The sign at a mineshaft's mouth.</summary>
    [DataField]
    public EntProtoId? ShaftSign = "CFMineSign";

    /// <summary>A breach: where one stage has broken into the next. Rough floor, the first stage's rock on its side and
    /// the next stage's crumbled brick on the other, and rubble along its sides.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> BreachFloor = "CFFloorBase";

    [DataField]
    public ProtoId<ContentTileDefinition> BreachInnerFloor = "CFFloorStonebricks";

    [DataField]
    public EntProtoId BreachWall = "CFWallStone";

    [DataField]
    public EntProtoId BreachInnerWall = "CFWallStonebrickOld";

    [DataField]
    public List<EntProtoId> Rubble = new();

    /// <summary>The chance for each tile at a breach's sides to have rubble. The middle is always kept clear.</summary>
    [DataField]
    public float RubbleChance = 0.4f;

    /// <summary>A built corridor of brick, lit by torches.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> CorridorFloor = "CFFloorStonebricks";

    [DataField]
    public EntProtoId CorridorWall = "CFWallStonebrick";

    [DataField]
    public EntProtoId? CorridorTorch = "CFWallmountTorchIgnited";

    [DataField]
    public int TorchEvery = 4;
}

/// <summary>One site of a mega dungeon, and how it is reached from the one before.</summary>
[DataDefinition]
public sealed partial class CFMegaStage
{
    [DataField(required: true)]
    public ProtoId<CFAdventureSitePrototype> Site;

    /// <summary>
    /// How far the site can reach back from its middle toward the stage before, in tiles, wall included. The middle is
    /// put this far past the gap, so the two never overlap: too small and they would.
    /// </summary>
    [DataField]
    public int Reach = 30;

    /// <summary>The ground between this stage and the one before, in tiles, which its link crosses.</summary>
    [DataField]
    public int Gap = 8;

    /// <summary>How this stage is reached from the one before. The first stage's is not used.</summary>
    [DataField]
    public CFMegaLink Link = CFMegaLink.Road;

    /// <summary>How wide the link is.</summary>
    [DataField]
    public int Width = 3;

    /// <summary>The encounters of this stage, in place of the site's own, so a long dungeon is not too long a fight.</summary>
    [DataField]
    public List<CFThreat>? Encounters;
}

/// <summary>One site of a mega dungeon below the ground, on a level of its own.</summary>
[DataDefinition]
public sealed partial class CFMegaDepth
{
    [DataField(required: true)]
    public ProtoId<CFAdventureSitePrototype> Site;

    /// <summary>The encounters of this depth, in place of the site's own. Every depth is at the adventure's level.</summary>
    [DataField]
    public List<CFThreat>? Encounters;

    /// <summary>
    /// How many ways lead down to this depth from the level above: for the first depth, buildings on the ground; for
    /// the others, stairs, spread apart. Fewer where only fewer fit. A lair has as many only if its own
    /// <see cref="CFLairGenerator.Ways"/> gives it the side chambers for them.
    /// </summary>
    [DataField]
    public int Ways = 2;

    /// <summary>
    /// How far the site can reach from its middle, in tiles, wall included. The first depth is moved off anything already
    /// dug on its level (a village's cellars) until nothing of that lies within this and 2 tiles more.
    /// </summary>
    [DataField]
    public int Reach = 40;
}

/// <summary>How one stage of a mega dungeon is reached from the one before.</summary>
public enum CFMegaLink : byte
{
    /// <summary>A beaten track over open ground.</summary>
    Road,

    /// <summary>A shored tunnel dug through a hill of rock.</summary>
    Mineshaft,

    /// <summary>A rough hole where one place has broken into another.</summary>
    Breach,

    /// <summary>A built corridor of brick, lit by torches.</summary>
    Corridor,
}

/// <summary>
/// A boss's lair, the end of a mega dungeon: a walled landing, which is its entrance, then a small room to rest in by a
/// bonfire, with supplies, then a passage to a round cavern where the boss waits, far enough from the room that it is
/// not woken by a party resting there. The landing is the only way in: a stair from the floor above comes down onto it
/// (<see cref="CFSiteShape.Arrivals"/>), and it opens only into the rest room. <see cref="CFLairShaper"/> lays it out
/// facing the way the party comes in.
/// </summary>
public sealed partial class CFLairGenerator : CFSiteGenerator
{
    /// <summary>The cavern's and the passage's floor.</summary>
    [DataField]
    public ProtoId<ContentTileDefinition> Floor = "CFFloorBase";

    /// <summary>The cavern's radius, in tiles, before its rim is made ragged.</summary>
    [DataField]
    public int Radius = 12;

    /// <summary>How far the rim may go in or out from the radius.</summary>
    [DataField]
    public int Rag = 2;

    /// <summary>The passage from the rest room to the cavern, in tiles, and how wide it is.</summary>
    [DataField]
    public int Passage = 4;

    [DataField]
    public int PassageWidth = 3;

    /// <summary>
    /// How many ways lead into the lair from the floor above: the landing before the rest room, and for each way past
    /// the first (two at the most) a side passage out from the cavern, across the way in, to a small chamber a stair
    /// comes down into. Those ways miss the rest room and come out beside the boss.
    /// </summary>
    [DataField]
    public int Ways = 1;

    /// <summary>How long a side passage is, from the cavern's rim at its widest to its chamber.</summary>
    [DataField]
    public int SidePassage = 3;

    /// <summary>The rest room's inside: its width across the way in, and its depth along it.</summary>
    [DataField]
    public int RestWidth = 5;

    [DataField]
    public int RestDepth = 4;

    [DataField]
    public EntProtoId RestWall = "CFWallStonebrick";

    [DataField]
    public ProtoId<ContentTileDefinition> RestFloor = "CFFloorStonebricks";

    /// <summary>How the rest room is furnished: the bonfire, the supplies.</summary>
    [DataField(required: true)]
    public ProtoId<CFSiteRoomPrototype> RestKind;

    /// <summary>The door from the rest room to the passage. Left null, an open doorway.</summary>
    [DataField]
    public EntProtoId? RestDoor;

    /// <summary>One of these waits in the cavern: an encounter spawner that brings the boss when the party comes near.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Bosses = new();

    /// <summary>
    /// How far the boss waits from every tile of the rest room, at least. The dragon's spawner wakes at 18 tiles, so
    /// more than that keeps the room safe.
    /// </summary>
    [DataField]
    public int SafeDistance = 20;

    /// <summary>What lies about the cavern: bones, rocks, crystals for light. Solid things never cut it apart.</summary>
    [DataField]
    public List<CFSiteScatter> Dressing = new();
}
