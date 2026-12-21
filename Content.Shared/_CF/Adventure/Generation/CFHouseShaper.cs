using System.Linq;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Adventure.Generation;

/// <summary>
/// Builds a ruined village (<see cref="CFHousesGenerator"/>). Streets three tiles wide cross in a square with a well,
/// with a side street now and then. Buildings stand in rows along both sides of each street, an alley between them,
/// their doors on the street: the kinds that must be there first, nearest the square. Each building's rooms are its
/// type's: the front room by the street, the others behind it, each with a doorway into the front room. Then the ruin:
/// walls fallen or stripped to frames, windows broken, floors broken or burned, roofs fallen in, rubble.
/// Pure: the same seed gives the same village.
/// </summary>
public static partial class CFHouseShaper
{
    /// <summary>
    /// A hand-mapped building to stamp: the tag and index of its prefab among those given, the tiles it covers, and
    /// the turn that brings its south-facing front round to the street.
    /// </summary>
    public readonly record struct Stamp(string Tag, int Index, Box2i Footprint, Angle Rotation);

    private sealed class Building
    {
        public Box2i Footprint;

        /// <summary>The way out to the street.</summary>
        public Vector2i Front;

        public CFBuildingType Type = default!;
        public readonly HashSet<Vector2i> Walls = new();
        public readonly HashSet<Vector2i> InnerWalls = new();
        public readonly HashSet<Vector2i> Inside = new();
        public readonly HashSet<Vector2i> Doorways = new();
        public readonly List<(Box2i Bounds, ProtoId<CFSiteRoomPrototype> Kind)> Rooms = new();
        public Vector2i Door;

        /// <summary>For a hand-mapped building, its prefab's tag and index; it is stamped, not built.</summary>
        public string? PrefabTag;

        public int PrefabIndex = -1;

        /// <summary>How many storeys it has, ground included. Above 1 only where the shaper was asked to raise.</summary>
        public int Storeys = 1;

        /// <summary>The layout of each upper storey, by depth (1 is the first storey up), once it has been raised.</summary>
        public readonly Dictionary<int, Building> Levels = new();

        /// <summary>What it is built of, set when it is built.</summary>
        public CFHouseMaterial Material = default!;

        /// <summary>The ground walls that fell, set when it is shelled.</summary>
        public readonly HashSet<Vector2i> Gaps = new();

        /// <summary>
        /// Per depth, the tiles that furniture and rubble must leave empty: round each stair, its arrival and the hole
        /// above it, and just inside each doorway cut for a balcony or a bridge. Depth 0 is the ground.
        /// </summary>
        public readonly Dictionary<int, HashSet<Vector2i>> Clear = new();

        /// <summary>Its ground rooms, put in the shape when it is shelled and furnished afterwards.</summary>
        public readonly List<CFSiteRoom> GroundRooms = new();

        /// <summary>The balcony tiles this building hung, per depth, so a bridge knows whose balcony it lands on.</summary>
        public readonly Dictionary<int, HashSet<Vector2i>> Balconies = new();

        /// <summary>For a building laid from a plan, the plan's id. Its levels below hold what the plan drew.</summary>
        public string? PlanId;

        public CFBuildingPlanEntry Plan;

        /// <summary>From a plan: every tile drawn on this level that is not a space, walls and holes included.</summary>
        public readonly HashSet<Vector2i> Built = new();

        /// <summary>From a plan: the windows, which are also among the walls.</summary>
        public readonly HashSet<Vector2i> Windows = new();

        /// <summary>From a plan: the open doorways with no door in them, which are also among the doorways.</summary>
        public readonly HashSet<Vector2i> OpenWays = new();

        /// <summary>From a plan: each painted wall, and the way from it into the room the painting faces.</summary>
        public readonly Dictionary<Vector2i, Vector2i> Paintings = new();

        /// <summary>From a plan: the open tiles a stair or ladder from below comes through.</summary>
        public readonly HashSet<Vector2i> Holes = new();

        /// <summary>
        /// From a plan: the ground floor's holes down to its basement. They are laid as floor with the rest, and dug
        /// open when the basement is (<see cref="Basements"/>); where it is not, they stay floor.
        /// </summary>
        public readonly HashSet<Vector2i> CellarHoles = new();

        /// <summary>From a plan, where the village is raised: the basement it draws, one level below the ground.</summary>
        public Building? DrawnBasement;

        /// <summary>Its basement, drawn or dug, once it is laid on the level below the ground.</summary>
        public Building? Basement;

        public readonly List<CFPlanFurniture> Furniture = new();
        public readonly List<CFHouseStair> PlanStairs = new();
        public readonly List<CFHouseLadder> PlanLadders = new();

        /// <summary>From a plan: each room's floor, holes included, by the room it is in.</summary>
        public readonly List<HashSet<Vector2i>> RoomTiles = new();
    }

    /// <summary>Marks tiles of the building at a depth to be left empty by furniture and rubble.</summary>
    private static void KeepClear(Building building, int depth, IEnumerable<Vector2i> tiles)
    {
        if (!building.Clear.TryGetValue(depth, out var clear))
            building.Clear[depth] = clear = new HashSet<Vector2i>();

        clear.UnionWith(tiles);
    }

    /// <summary>One side of one street, walked outward from the square, where buildings are put in a row.</summary>
    private sealed class Row
    {
        /// <summary>The way along the street, out from the square.</summary>
        public Vector2i Along;

        /// <summary>The way from the street to the buildings on this side.</summary>
        public Vector2i Out;

        /// <summary>The tile on the street's edge where the next building's front wall would start.</summary>
        public Vector2i Cursor;

        /// <summary>How far the row may go.</summary>
        public int Left;

        public bool Done;
    }

    public static List<Stamp> Shape(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        IReadOnlyDictionary<string, IReadOnlyList<Vector2i>> prefabs,
        int seed,
        Vector2i middle,
        CFSiteShape shape,
        bool raise = false,
        IReadOnlyDictionary<string, CFBuildingPlanEntry>? plans = null,
        IReadOnlyDictionary<string, CFBuildingPlanLegendPrototype>? legends = null,
        CFLevelBudget? budget = null)
    {
        var levels = budget ?? CFLevelBudget.Default;
        var random = new System.Random(seed);

        // Basements roll on a stream of their own, so the rest of a village comes out as it did before it had any.
        var cellars = new System.Random(seed * 31 + 7919);
        var book = new PlanBook(plans, raise, levels);
        shape.WallIn = false;
        shape.Ground = gen.Ground;

        var half = gen.Size / 2;
        var area = new Box2i(middle - new Vector2i(half, half), middle + new Vector2i(half, half));
        shape.Extent = area;

        var streets = new HashSet<Vector2i>();
        var rows = Streets(gen, area, middle, streets, shape.Gates, random);

        var buildings = Place(gen, kinds, area, rows, streets, prefabs, book, random);
        var footprints = new HashSet<Vector2i>();
        foreach (var building in buildings)
        {
            AddRect(footprints, building.Footprint);
        }

        foreach (var tile in CFSiteTiles.Sorted(streets))
        {
            shape.Tiles[tile] = gen.Street;
            shape.Floor.Add(tile);
            shape.Walkable.Add(tile);
        }

        // First the shells: floors, walls, doors and fallen walls, with nothing in them yet.
        var stamps = new List<Stamp>();
        foreach (var building in buildings)
        {
            if (building.PrefabTag is { } tag)
            {
                stamps.Add(new Stamp(tag, building.PrefabIndex, building.Footprint, Turn(building.Front)));
                Prefab(building, shape);
                continue;
            }

            if (raise && building.PlanId == null)
                building.Storeys = RollStoreys(building.Type, random, levels.Above);

            Shell(gen, kinds, building, shape, random);
        }

        // Then the openings: storeys and their stairs, balconies and bridges, each marking what must stay clear.
        if (raise)
        {
            if (levels.Below >= 1)
                Basements(gen, kinds, buildings, shape, cellars);

            Tunnels(gen, buildings, shape);
            Storeys(gen, kinds, buildings, shape, random);
            Balconies(gen, buildings, shape, random);
            Bridges(gen, buildings, shape, random);
            if (gen.StairOutline is { } outline)
                OutlineStairs(shape, outline);
        }

        // A building that stayed one storey gets its flat roof, unless the village has upper levels and its material a
        // roof tile: then it gets the pitched roof above instead, as every raised building does.
        foreach (var building in buildings)
        {
            if (building.PrefabTag == null && building.Storeys <= 1 && !(raise && building.Material.RoofTile != null))
                FlatRoof(gen, building, shape, random);
        }

        // Every stair, balcony and bridge is placed, so each level's clear tiles are final: the server keeps crates and
        // the core off them as well.
        foreach (var building in buildings)
        {
            foreach (var (depth, clear) in building.Clear)
            {
                if (depth == 0)
                    shape.KeepClear.UnionWith(clear);
                else if (shape.Levels.TryGetValue(depth, out var up))
                    up.KeepClear.UnionWith(clear);
            }
        }

        // Only now is anything furnished, so nothing has to be taken away again to make room.
        var hung = new HashSet<Vector2i>();
        foreach (var building in buildings)
        {
            if (building.PlanId != null)
                DressPlan(kinds, building, shape, random);
            else if (building.PrefabTag == null)
                Dress(kinds, legends, building, shape, hung, random);
        }

        // The basements, those always built first, so their rooms come first for encounters: a tavern's cellar and a
        // temple's crypt before a house's root cellar.
        foreach (var building in buildings.OrderByDescending(b => b.Type.BasementChance))
        {
            DressBasement(kinds, building, shape, cellars);
        }

        foreach (var building in buildings)
        {
            if (building.PrefabTag == null)
                Rubble(gen, building, shape, random);
        }

        if (raise)
            PitchedRoofs(gen, buildings, shape, random);

        if (gen.Well is { } well)
        {
            shape.Walkable.Remove(middle);
            shape.Place(middle, well, solid: true);
        }

        var yard = new List<Vector2i>();
        for (var x = area.Left; x < area.Right; x++)
        {
            for (var y = area.Bottom; y < area.Top; y++)
            {
                var tile = new Vector2i(x, y);
                if (footprints.Contains(tile) || streets.Contains(tile))
                    continue;

                shape.GroundTiles.Add(tile);
                shape.Walkable.Add(tile);
                yard.Add(tile);
            }
        }

        Scatter(gen, shape, yard, footprints, streets, random);
        return stamps;
    }

    /// <summary>Rolls 1 to <paramref name="maxStoreys"/> storeys by the type's weights. A type with none is always 1, and rolls nothing.</summary>
    private static int RollStoreys(CFBuildingType type, System.Random random, int maxStoreys)
    {
        var count = Math.Min(Math.Max(1, maxStoreys), type.Storeys.Count);
        var total = 0f;
        for (var i = 0; i < count; i++)
        {
            total += Math.Max(0f, type.Storeys[i]);
        }

        if (total <= 0f)
            return 1;

        var roll = random.NextDouble() * total;
        for (var i = 0; i < count; i++)
        {
            roll -= Math.Max(0f, type.Storeys[i]);
            if (roll < 0)
                return i + 1;
        }

        return 1;
    }

    /// <summary>The turn that brings a front mapped facing south round to face <paramref name="front"/>.</summary>
    public static Angle Turn(Vector2i front)
    {
        return front switch
        {
            { X: > 0 } => Angle.FromDegrees(90),
            { Y: > 0 } => Angle.FromDegrees(180),
            { X: < 0 } => Angle.FromDegrees(270),
            _ => Angle.Zero,
        };
    }

    /// <summary>
    /// A hand-mapped building's place in the shape: all of it walkable until the stamp says where its walls and doors
    /// are, and its inside one room for an encounter, its back wall away from the street.
    /// </summary>
    private static void Prefab(Building building, CFSiteShape shape)
    {
        var box = building.Footprint;
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                var tile = new Vector2i(x, y);
                shape.Floor.Add(tile);
                shape.Walkable.Add(tile);
            }
        }

        shape.Rooms.Add(new CFSiteRoom(new Box2i(box.Left + 1, box.Bottom + 1, box.Right - 1, box.Top - 1))
        {
            Kind = "prefab",
            Back = -building.Front,
        });
    }

    /// <summary>
    /// Lays the square and the streets, and returns the rows of building places along them, nearest the square first.
    /// </summary>
    private static List<Row> Streets(
        CFHousesGenerator gen,
        Box2i area,
        Vector2i middle,
        HashSet<Vector2i> streets,
        List<(Vector2i Tile, Vector2i Out)> gates,
        System.Random random)
    {
        var plaza = gen.PlazaSize / 2;
        var width = gen.StreetWidth / 2;
        AddRect(streets, new Box2i(middle - new Vector2i(plaza, plaza), middle + new Vector2i(plaza + 1, plaza + 1)));

        var rows = new List<Row>();
        var reach = (area.Width - 2) / 2;
        foreach (var along in CFSiteTiles.Cardinal)
        {
            var across = new Vector2i(along.Y, along.X);
            for (var k = 0; k <= reach; k++)
            {
                for (var w = -width; w <= width; w++)
                {
                    streets.Add(middle + along * k + across * w);
                }
            }

            // The street's mouth at the village's edge, where a road from outside can come in.
            gates.Add((middle + along * reach, along));

            // A row on each side, starting past the square.
            foreach (var side in new[] { across, -across })
            {
                rows.Add(new Row
                {
                    Along = along,
                    Out = side,
                    Cursor = middle + along * (plaza + 1) + side * (width + 1),
                    Left = reach - plaza - 1,
                });
            }
        }

        // Side streets: one running alongside a main street further out, from the cross street to the edge.
        foreach (var along in new[] { new Vector2i(1, 0), new Vector2i(0, 1) })
        {
            if (random.NextDouble() >= gen.SideStreetChance)
                continue;

            var across = new Vector2i(along.Y, along.X);
            var sign = random.Next(2) == 0 ? 1 : -1;
            var offset = random.Next(13, 17);
            var direction = random.Next(2) == 0 ? along : -along;
            var start = middle + across * (sign * offset);
            for (var k = -width; k <= reach; k++)
            {
                for (var w = -width; w <= width; w++)
                {
                    var tile = start + direction * k + across * w;
                    if (area.Contains(tile, false))
                        streets.Add(tile);
                }
            }

            gates.Add((start + direction * reach, direction));

            foreach (var side in new[] { across, -across })
            {
                rows.Add(new Row
                {
                    Along = direction,
                    Out = side,
                    Cursor = start + direction * (width + 2) + side * (width + 1),
                    Left = reach - width - 2,
                });
            }
        }

        return rows;
    }

    /// <summary>
    /// Walks the rows in turn, putting one building in each per round, so the first buildings stand nearest the square.
    /// The kinds that must be there come first, then the rest by weight.
    /// </summary>
    private static List<Building> Place(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> roomKinds,
        Box2i area,
        List<Row> rows,
        HashSet<Vector2i> streets,
        IReadOnlyDictionary<string, IReadOnlyList<Vector2i>> prefabs,
        PlanBook book,
        System.Random random)
    {
        var buildings = new List<Building>();
        var taken = new HashSet<Vector2i>();
        var counts = new Dictionary<string, int>();
        var queue = new List<CFBuildingType>();
        foreach (var type in gen.Buildings)
        {
            for (var i = 0; i < type.Min; i++)
            {
                queue.Add(type);
            }
        }

        CFRoomDresser.Shuffle(queue, random);

        while (buildings.Count < gen.MaxBuildings && rows.Any(r => !r.Done))
        {
            foreach (var row in rows)
            {
                if (row.Done || buildings.Count >= gen.MaxBuildings)
                    continue;

                var placed = false;
                for (var shift = 0; shift < 4 && !placed && row.Left > 0; shift++)
                {
                    var wanted = queue.Count > 0 ? queue[0] : PickType(gen, counts, random);
                    if (wanted == null)
                        break;

                    var types = new List<CFBuildingType> { wanted };
                    types.AddRange(gen.Buildings.Where(t => t != wanted && t.Min == 0));
                    foreach (var type in types)
                    {
                        if (counts.GetValueOrDefault(type.Name) >= type.Max)
                            continue;

                        if (TryBuilding(gen, roomKinds, area, row, type, streets, taken, prefabs, book, random) is not { } building)
                            continue;

                        buildings.Add(building);
                        counts[type.Name] = counts.GetValueOrDefault(type.Name) + 1;
                        if (queue.Count > 0 && type == queue[0])
                            queue.RemoveAt(0);

                        var width = row.Along.X != 0 ? building.Footprint.Width : building.Footprint.Height;
                        row.Cursor += row.Along * (width + gen.Alley);
                        row.Left -= width + gen.Alley;
                        placed = true;
                        break;
                    }

                    if (!placed)
                    {
                        row.Cursor += row.Along;
                        row.Left--;
                    }
                }

                if (!placed || row.Left <= 0)
                    row.Done |= row.Left <= 0 || !placed;
            }
        }

        return buildings;
    }

    private static CFBuildingType? PickType(CFHousesGenerator gen, Dictionary<string, int> counts, System.Random random)
    {
        var total = 0f;
        foreach (var type in gen.Buildings)
        {
            if (counts.GetValueOrDefault(type.Name) < type.Max)
                total += type.Weight;
        }

        var roll = random.NextDouble() * total;
        foreach (var type in gen.Buildings)
        {
            if (counts.GetValueOrDefault(type.Name) >= type.Max)
                continue;

            roll -= type.Weight;
            if (roll <= 0)
                return type;
        }

        return null;
    }

    /// <summary>A building of the type at the row's cursor, if it fits clear of the streets and the other buildings.</summary>
    private static Building? TryBuilding(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> roomKinds,
        Box2i area,
        Row row,
        CFBuildingType type,
        HashSet<Vector2i> streets,
        HashSet<Vector2i> taken,
        IReadOnlyDictionary<string, IReadOnlyList<Vector2i>> prefabs,
        PlanBook book,
        System.Random random)
    {
        // A hand-mapped building of this type, now and then, if one fits what is left of the row. Not in a raised
        // village for a type that always has a basement (a tavern, a temple): a prefab has none, so it takes a plan or
        // the generated layout instead. A flat village or a sky ruin draws as it always did.
        string? prefabTag = null;
        var prefabIndex = -1;
        var needsBasement = book.Raise && book.Budget.Below >= 1 && type.BasementChance >= 1f;
        if (!needsBasement && type.PrefabTag is { } tag && prefabs.TryGetValue(tag, out var sizes) && sizes.Count > 0
            && random.NextDouble() < type.PrefabChance)
        {
            var fitting = new List<int>();
            for (var i = 0; i < sizes.Count; i++)
            {
                if (sizes[i].X <= row.Left)
                    fitting.Add(i);
            }

            if (fitting.Count > 0)
            {
                prefabIndex = fitting[random.Next(fitting.Count)];
                prefabTag = tag;
            }
        }

        // Else one drawn by hand, now and then, if one fits.
        string? planId = null;
        if (prefabTag == null)
            planId = PickPlan(gen, type, row.Left, book, random);

        int width, depth;
        if (prefabTag != null)
        {
            width = prefabs[prefabTag][prefabIndex].X;
            depth = prefabs[prefabTag][prefabIndex].Y;
        }
        else if (planId != null)
        {
            width = book.Parsed[planId].Width;
            depth = book.Parsed[planId].Height;
        }
        else
        {
            width = random.Next(type.MinWidth, type.MaxWidth + 1);
            depth = random.Next(type.MinDepth, type.MaxDepth + 1);
        }

        if (width > row.Left)
            return null;

        // A hand-mapped or hand-drawn building stands right on the street, its front door on the street's edge.
        var setback = prefabTag == null && planId == null && random.NextDouble() < gen.SetbackChance ? 1 : 0;
        var start = row.Cursor + row.Out * setback;
        var corner = start + row.Along * (width - 1) + row.Out * (depth - 1);
        var footprint = new Box2i(
            Math.Min(start.X, corner.X),
            Math.Min(start.Y, corner.Y),
            Math.Max(start.X, corner.X) + 1,
            Math.Max(start.Y, corner.Y) + 1);

        if (footprint.Left <= area.Left || footprint.Bottom <= area.Bottom || footprint.Right >= area.Right || footprint.Top >= area.Top)
            return null;

        // Clear of the streets, and of other buildings by the alley.
        for (var x = footprint.Left - gen.Alley; x < footprint.Right + gen.Alley; x++)
        {
            for (var y = footprint.Bottom - gen.Alley; y < footprint.Top + gen.Alley; y++)
            {
                var tile = new Vector2i(x, y);
                if (taken.Contains(tile))
                    return null;

                var inside = x >= footprint.Left && x < footprint.Right && y >= footprint.Bottom && y < footprint.Top;
                if (inside && streets.Contains(tile))
                    return null;
            }
        }

        var building = new Building
        {
            Footprint = footprint,
            Front = -row.Out,
            Type = type,
            PrefabTag = prefabTag,
            PrefabIndex = prefabIndex,
        };

        if (prefabTag != null)
        {
            AddRect(taken, footprint);
            return building;
        }

        if (planId != null)
        {
            LayPlan(gen, building, planId, book, random);
            AddRect(taken, footprint);
            return building;
        }

        if (!Lay(building, building.Type.Rooms, random, roomKinds, building.Type.MixBackRooms))
            return null;

        AddRect(taken, footprint);

        // A building set back from the street gets a path three wide from its door.
        if (setback > 0)
        {
            var across = new Vector2i(building.Front.Y, building.Front.X);
            for (var w = -1; w <= 1; w++)
            {
                streets.Add(building.Door + building.Front + across * w);
            }
        }

        return building;
    }

    /// <summary>
    /// Splits the inside into the type's rooms (the front one by the street, the rest behind it), and picks the door.
    /// </summary>
    private static bool Lay(
        Building building,
        IReadOnlyList<ProtoId<CFSiteRoomPrototype>> kinds,
        System.Random random,
        IReadOnlyDictionary<string, CFSiteRoomPrototype>? roomKinds = null,
        bool mix = false)
    {
        var box = building.Footprint;
        AddRect(building.Inside, new Box2i(box.Left + 1, box.Bottom + 1, box.Right - 1, box.Top - 1));
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                if (x == box.Left || x == box.Right - 1 || y == box.Bottom || y == box.Top - 1)
                    building.Walls.Add(new Vector2i(x, y));
            }
        }

        // Inside in the building's own terms: u along the street, v back from it.
        var front = building.Front;
        var alongStreet = front.Y != 0;
        var u = alongStreet ? box.Width - 2 : box.Height - 2;
        var v = alongStreet ? box.Height - 2 : box.Width - 2;
        var smallest = building.Type.SmallestRoom;
        if (u < smallest || v < smallest)
            return false;

        Vector2i World(int a, int b)
        {
            return front switch
            {
                { Y: < 0 } => new Vector2i(box.Left + 1 + a, box.Bottom + 1 + b),
                { Y: > 0 } => new Vector2i(box.Left + 1 + a, box.Top - 2 - b),
                { X: < 0 } => new Vector2i(box.Left + 1 + b, box.Bottom + 1 + a),
                _ => new Vector2i(box.Right - 2 - b, box.Bottom + 1 + a),
            };
        }

        Box2i Rect(int a0, int b0, int a1, int b1)
        {
            var p = World(a0, b0);
            var q = World(a1 - 1, b1 - 1);
            return new Box2i(Math.Min(p.X, q.X), Math.Min(p.Y, q.Y), Math.Max(p.X, q.X) + 1, Math.Max(p.Y, q.Y) + 1);
        }

        var back = kinds.Count - 1;
        var frontDepth = Math.Clamp((int) Math.Round(v * building.Type.FrontShare), smallest, v);
        var backDepth = v - frontDepth - 1;
        while (back > 0 && (backDepth < smallest || u < back * smallest + back - 1))
        {
            if (backDepth < smallest && v >= smallest * 2 + 1)
            {
                frontDepth = v - smallest - 1;
                backDepth = smallest;
                continue;
            }

            back = backDepth < smallest ? 0 : back - 1;
        }

        int frontRoomWidth;
        if (back == 0)
        {
            frontRoomWidth = u;
            building.Rooms.Add((Rect(0, 0, u, v), kinds[0]));
        }
        else
        {
            frontRoomWidth = u;
            building.Rooms.Add((Rect(0, 0, u, frontDepth), kinds[0]));

            // The wall between the front room and the back, with a doorway into each back room.
            var widths = new int[back];
            var share = (u - (back - 1)) / back;
            for (var i = 0; i < back; i++)
            {
                widths[i] = share;
            }

            widths[back - 1] += u - (back - 1) - share * back;
            var a = 0;
            var left = new List<ProtoId<CFSiteRoomPrototype>>();
            for (var i = 1; i < kinds.Count; i++)
            {
                left.Add(kinds[i]);
            }

            // Mixed, one back room may be as wide as a wide block (a five-by-three suite), the rest split as before.
            if (mix && roomKinds != null && WideSlots(left, roomKinds, widths, u, backDepth, smallest, random) is { } wide)
            {
                widths = wide;
                back = widths.Length;
            }

            for (var i = 0; i < back; i++)
            {
                var kind = BackKind(left, widths[i], backDepth, roomKinds, mix, random);
                building.Rooms.Add((Rect(a, frontDepth + 1, a + widths[i], v), kind));
                var doorway = a + random.Next(widths[i]);
                for (var k = a; k < a + widths[i]; k++)
                {
                    var tile = World(k, frontDepth);
                    if (k == doorway)
                        building.Doorways.Add(tile);
                    else
                        building.InnerWalls.Add(tile);
                }

                // The wall between this back room and the next, and the corner it shares with the dividing wall.
                if (i < back - 1)
                {
                    var wall = a + widths[i];
                    building.InnerWalls.Add(World(wall, frontDepth));
                    for (var b = frontDepth + 1; b < v; b++)
                    {
                        building.InnerWalls.Add(World(wall, b));
                    }
                }

                a += widths[i] + 1;
            }
        }

        foreach (var tile in building.InnerWalls)
        {
            building.Inside.Remove(tile);
        }

        // The front door, in the front wall of the front room, off its ends.
        var span = Math.Max(1, frontRoomWidth - 2);
        var along = frontRoomWidth >= 3 ? 1 + random.Next(span) : 0;
        building.Door = World(along, 0) + front;
        building.Doorways.Add(building.Door);
        return true;
    }

    /// <summary>
    /// The back rooms' widths with one of them as wide as the widest block of the kinds <paramref name="left"/> that is
    /// wider than the usual split and fits <paramref name="depth"/> deep, when the rest of the row still holds another
    /// room at least <paramref name="smallest"/> across, so a house keeps three rooms; half the time. Null otherwise.
    /// </summary>
    private static int[]? WideSlots(
        List<ProtoId<CFSiteRoomPrototype>> left,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> roomKinds,
        int[] widths,
        int u,
        int depth,
        int smallest,
        System.Random random)
    {
        var usual = widths.Max();
        var wide = 0;
        foreach (var id in left)
        {
            if (!roomKinds.TryGetValue(id.Id, out var kind))
                continue;

            foreach (var rows in kind.Layouts)
            {
                if (rows.Count == 0)
                    continue;

                var across = rows[0].Length;
                if (across > usual && across <= u && rows.Count <= depth)
                    wide = Math.Max(wide, across);
            }
        }

        if (wide == 0)
            return null;

        var rest = u - wide - 1;
        var others = rest >= smallest ? Math.Min(widths.Length - 1, (rest + 1) / (smallest + 1)) : 0;
        if (others < 1 || random.Next(2) != 0)
            return null;

        var result = new int[others + 1];
        var share = (rest - (others - 1)) / others;
        var at = random.Next(2) == 0 ? 0 : others;
        for (var i = 0; i <= others; i++)
        {
            if (i == at)
            {
                result[i] = wide;
                continue;
            }

            result[i] = share;
        }

        // What is left over goes to the last of the narrow rooms.
        var last = at == others ? others - 1 : others;
        result[last] += rest - (others - 1) - share * others;
        return result;
    }

    /// <summary>
    /// The kind of a back room <paramref name="width"/> by <paramref name="depth"/>, taken out of <paramref name="left"/>.
    /// Mixed, one at random of the kinds with the biggest layout that fits the room (so a five-wide room is a suite or a
    /// hearth kitchen, and a small kind with a three-by-three block may take a three-by-three room); where no layout
    /// fits, one at random of those with the biggest <c>minSize</c> that fits its shorter side. Not mixed, the first
    /// that fits. Where none fits, or the kinds are not known, the first left.
    /// </summary>
    private static ProtoId<CFSiteRoomPrototype> BackKind(
        List<ProtoId<CFSiteRoomPrototype>> left,
        int width,
        int depth,
        IReadOnlyDictionary<string, CFSiteRoomPrototype>? roomKinds,
        bool mix,
        System.Random random)
    {
        var size = Math.Min(width, depth);
        int MinSize(ProtoId<CFSiteRoomPrototype> id) =>
            roomKinds != null && roomKinds.TryGetValue(id.Id, out var kind) ? kind.MinSize : 0;

        int BlockArea(ProtoId<CFSiteRoomPrototype> id)
        {
            if (roomKinds == null || !roomKinds.TryGetValue(id.Id, out var kind))
                return 0;

            var area = 0;
            foreach (var rows in kind.Layouts)
            {
                if (rows.Count > 0 && CFRoomDresser.LayoutFits(rows[0].Length, rows.Count, width, depth))
                    area = Math.Max(area, CFRoomDresser.LayoutArea(rows));
            }

            return area;
        }

        var index = 0;
        var biggest = 0;
        var withBlock = new List<int>();
        if (mix)
        {
            for (var i = 0; i < left.Count; i++)
            {
                var area = BlockArea(left[i]);
                if (area == 0 || area < biggest)
                    continue;

                if (area > biggest)
                {
                    biggest = area;
                    withBlock.Clear();
                }

                withBlock.Add(i);
            }
        }

        if (withBlock.Count > 0)
        {
            index = withBlock[random.Next(withBlock.Count)];
        }
        else if (mix)
        {
            var best = -1;
            var fitting = new List<int>();
            for (var i = 0; i < left.Count; i++)
            {
                var min = MinSize(left[i]);
                if (min > size || min < best)
                    continue;

                if (min > best)
                {
                    best = min;
                    fitting.Clear();
                }

                fitting.Add(i);
            }

            if (fitting.Count > 0)
                index = fitting[random.Next(fitting.Count)];
        }
        else
        {
            for (var i = 0; i < left.Count; i++)
            {
                if (MinSize(left[i]) <= size)
                {
                    index = i;
                    break;
                }
            }
        }

        var chosen = left[index];
        left.RemoveAt(index);
        return chosen;
    }

    /// <summary>
    /// Shells one building, procedural or from a plan: its material, then its ground floor laid by
    /// <see cref="LayLevel"/> (floor, walls and their ruin, windows and the doors), and its rooms put in the shape. It is
    /// neither roofed nor furnished: that waits until the stairs, balconies and bridges are known.
    /// </summary>
    private static void Shell(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building building,
        CFSiteShape shape,
        System.Random random)
    {
        var drawn = building.PlanId != null;
        var allowed = drawn ? PlanMaterials(gen, building) : TypeMaterials(gen, building.Type);
        var material = allowed[random.Next(allowed.Count)];
        building.Material = material;
        if (drawn)
        {
            foreach (var level in building.Levels.Values)
            {
                level.Material = material;
            }

            shape.Plans.Add(new CFPlacedPlan(building.PlanId!, building.Footprint, building.Front, building.Door));
        }

        LayLevel(gen, kinds, building, material, shape, ground: true, drawn, holes: null, random);

        // The way down to a basement is kept clear for when there is one.
        foreach (var hole in building.CellarHoles)
        {
            KeepClear(building, 0, Around(hole));
        }

        foreach (var (bounds, kindId) in building.Rooms)
        {
            kinds.TryGetValue(kindId, out var kind);
            var room = new CFSiteRoom(bounds, kind?.Encounter ?? true)
            {
                Kind = kindId,
                LootCrate = kind?.LootCrate,
                Back = -building.Front,
            };
            shape.Rooms.Add(room);
            building.GroundRooms.Add(room);
        }
    }

    /// <summary>The materials a type may be built of: those it names, or any.</summary>
    private static List<CFHouseMaterial> TypeMaterials(CFHousesGenerator gen, CFBuildingType type)
    {
        var allowed = type.Materials.Count > 0
            ? gen.Materials.Where(m => type.Materials.Contains(m.Name)).ToList()
            : gen.Materials;
        return allowed.Count == 0 ? gen.Materials : allowed;
    }

    /// <summary>
    /// Lays one level of a building on <paramref name="on"/>, the ground or a storey, procedural or from a plan
    /// (<paramref name="drawn"/>): floors by room kind, some broken; a door in each doorway but the open ones; on the
    /// ground the front door, which may be gone; the outer walls, which on the ground may have fallen, and may be
    /// stripped to frames or, where nobody drew the windows, be windows; and the inner walls. Painted walls stand whole.
    /// A storey's <paramref name="holes"/>, the opening a procedural stair or ladder comes up through, and its doorways
    /// get no floor tile of their own.
    /// </summary>
    private static void LayLevel(
        CFHousesGenerator gen,
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building level,
        CFHouseMaterial material,
        CFSiteShape on,
        bool ground,
        bool drawn,
        Vector2i[]? holes,
        System.Random random)
    {
        var floor = material.Floors[random.Next(material.Floors.Count)];
        var roomFloor = RoomFloors(kinds, level, floor, random);

        foreach (var tile in CFSiteTiles.Sorted(level.Inside))
        {
            if (!ground && (holes != null && Array.IndexOf(holes, tile) >= 0 || level.Doorways.Contains(tile)))
                continue;

            on.Tiles[tile] = BrokenFloor(gen, material, roomFloor(tile), random);
            on.Floor.Add(tile);
            on.Walkable.Add(tile);
        }

        // Every room is walled off from the next, with a door in the doorway between them.
        foreach (var tile in CFSiteTiles.Sorted(level.Doorways))
        {
            on.Tiles[tile] = floor;
            on.Floor.Add(tile);
            if (ground && tile == level.Door)
                continue;

            PlaceDoor(level, material, on, tile, random);
        }

        // The front door, or an empty doorway where it has gone.
        if (ground)
        {
            if (!level.OpenWays.Contains(level.Door) && material.Doors.Count > 0 && random.NextDouble() >= gen.MissingDoorChance)
            {
                on.Crossable.Add(level.Door);
                on.Place(level.Door, material.Doors[random.Next(material.Doors.Count)], solid: false);
            }
            else
            {
                on.Walkable.Add(level.Door);
            }
        }

        foreach (var tile in CFSiteTiles.Sorted(level.Walls))
        {
            if (ground && tile == level.Door)
                continue;

            on.Tiles[tile] = floor;
            LayWall(gen, level, material, on, tile, ground, drawn, floor, random);
        }

        foreach (var tile in CFSiteTiles.Sorted(level.InnerWalls))
        {
            on.Tiles[tile] = floor;
            on.Place(tile, level.Windows.Contains(tile) ? Window(gen, material, random) : material.Wall, solid: true);
        }
    }

    /// <summary>A door in a doorway, or an open way where the plan drew one or the material has no doors.</summary>
    private static void PlaceDoor(Building level, CFHouseMaterial material, CFSiteShape on, Vector2i tile, System.Random random)
    {
        if (!level.OpenWays.Contains(tile) && material.Doors.Count > 0)
        {
            on.Crossable.Add(tile);
            on.Place(tile, material.Doors[random.Next(material.Doors.Count)], solid: false);
        }
        else
        {
            on.Walkable.Add(tile);
        }
    }

    /// <summary>
    /// One outer wall tile: a window where a plan drew one; on the ground, a straight wall away from the front door may
    /// have fallen into a walkable gap; a straight wall may be a bare frame, or a window where no plan drew the windows;
    /// else the wall. A painted wall is never straight, so it stands.
    /// </summary>
    private static void LayWall(
        CFHousesGenerator gen,
        Building level,
        CFHouseMaterial material,
        CFSiteShape on,
        Vector2i tile,
        bool ground,
        bool drawn,
        ProtoId<ContentTileDefinition> floor,
        System.Random random)
    {
        if (level.Windows.Contains(tile))
        {
            on.Place(tile, Window(gen, material, random), solid: true);
            return;
        }

        var straight = !level.Paintings.ContainsKey(tile) && Straight(level, tile);
        var roll = random.NextDouble();
        if (ground)
        {
            var byDoor = Math.Abs(tile.X - level.Door.X) + Math.Abs(tile.Y - level.Door.Y) <= 1;
            if (straight && !byDoor && roll < gen.GapChance)
            {
                // Fallen: the gap can be walked through.
                level.Gaps.Add(tile);
                on.Tiles[tile] = BrokenFloor(gen, material, floor, random);
                on.Floor.Add(tile);
                on.Walkable.Add(tile);
                return;
            }

            roll -= gen.GapChance;
        }

        EntProtoId wall;
        if (straight && material.Frame is { } frame && roll < gen.FrameChance)
        {
            wall = frame;
            on.Bare.Add(tile);
        }
        else if (!drawn && straight && material.Window != null && roll < gen.FrameChance + gen.WindowChance)
            wall = Window(gen, material, random);
        else
            wall = material.Wall;

        on.Place(tile, wall, solid: true);
    }

    /// <summary>A window, broken now and then, or the wall where the material has none.</summary>
    private static EntProtoId Window(CFHousesGenerator gen, CFHouseMaterial material, System.Random random)
    {
        if (material.Window is not { } window)
            return material.Wall;

        return material.BrokenWindow is { } broken && random.NextDouble() < gen.BrokenWindowChance ? broken : window;
    }

    /// <summary>The floor, or now and then one of the material's broken floors in its place.</summary>
    private static ProtoId<ContentTileDefinition> BrokenFloor(
        CFHousesGenerator gen,
        CFHouseMaterial material,
        ProtoId<ContentTileDefinition> whole,
        System.Random random)
    {
        return material.BrokenFloors.Count > 0 && random.NextDouble() < gen.BrokenFloorChance
            ? material.BrokenFloors[random.Next(material.BrokenFloors.Count)]
            : whole;
    }

    /// <summary>
    /// The floor of each tile of a level: its room kind's, drawn once per room, or the building's. A plan's room is
    /// the tiles it was filled over; a procedural room its bounds, the last room listed winning.
    /// </summary>
    private static Func<Vector2i, ProtoId<ContentTileDefinition>> RoomFloors(
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        Building level,
        ProtoId<ContentTileDefinition> floor,
        System.Random random)
    {
        var floors = new List<ProtoId<ContentTileDefinition>>();
        foreach (var (_, kindId) in level.Rooms)
        {
            floors.Add(kinds.TryGetValue(kindId, out var kind) && kind.Floors.Count > 0
                ? kind.Floors[random.Next(kind.Floors.Count)]
                : floor);
        }

        if (level.RoomTiles.Count > 0)
        {
            var byTile = new Dictionary<Vector2i, ProtoId<ContentTileDefinition>>();
            for (var i = 0; i < level.RoomTiles.Count && i < floors.Count; i++)
            {
                foreach (var at in level.RoomTiles[i])
                {
                    byTile[at] = floors[i];
                }
            }

            return tile => byTile.GetValueOrDefault(tile, floor);
        }

        return tile =>
        {
            var whole = floor;
            for (var i = 0; i < floors.Count; i++)
            {
                if (In(level.Rooms[i].Bounds, tile))
                    whole = floors[i];
            }

            return whole;
        };
    }

    /// <summary>The share of roof that has fallen in within a tile of a fallen wall, flat or pitched.</summary>
    private const double FallenRoofByGap = 0.6;

    /// <summary>The flat roof of a building of one storey, fallen in here and there, and mostly where the wall is down.</summary>
    private static void FlatRoof(CFHousesGenerator gen, Building building, CFSiteShape shape, System.Random random)
    {
        if (building.Material.Roof is not { } roof)
            return;

        var gaps = building.Gaps;
        for (var x = building.Footprint.Left; x < building.Footprint.Right; x++)
        {
            for (var y = building.Footprint.Bottom; y < building.Footprint.Top; y++)
            {
                var tile = new Vector2i(x, y);
                if (building.PlanId != null && !building.Built.Contains(tile) || shape.Holes.Contains(tile))
                    continue;

                var nearGap = gaps.Any(gap => Math.Abs(gap.X - tile.X) <= 1 && Math.Abs(gap.Y - tile.Y) <= 1);
                if (random.NextDouble() >= (nearGap ? FallenRoofByGap : gen.RoofHoleChance))
                    shape.Place(tile, roof, solid: false);
            }
        }
    }

    /// <summary>
    /// Furnishes every room of a building, ground and upper storeys, its back wall away from the street, leaving the
    /// building's <see cref="Building.Clear"/> tiles empty on each.
    /// </summary>
    private static void Dress(
        IReadOnlyDictionary<string, CFSiteRoomPrototype> kinds,
        IReadOnlyDictionary<string, CFBuildingPlanLegendPrototype>? legends,
        Building building,
        CFSiteShape shape,
        HashSet<Vector2i> hung,
        System.Random random)
    {
        var doorways = new HashSet<Vector2i>(building.Doorways);
        doorways.UnionWith(building.Gaps);
        var groundClear = building.Clear.GetValueOrDefault(0);
        foreach (var room in building.GroundRooms)
        {
            if (room.Kind is { } kindId && kinds.TryGetValue(kindId, out var kind))
                CFRoomDresser.Dress(shape, room, kind, doorways, hung, random, groundClear, LegendOf(legends, kind));
        }

        for (var depth = 1; depth < building.Storeys; depth++)
        {
            if (!building.Levels.TryGetValue(depth, out var level) || !shape.Levels.TryGetValue(depth, out var up))
                continue;

            var clear = building.Clear.GetValueOrDefault(depth);
            var upHung = new HashSet<Vector2i>();
            foreach (var (bounds, kindId) in level.Rooms)
            {
                kinds.TryGetValue(kindId, out var kind);
                var room = new CFSiteRoom(bounds, kind?.Encounter ?? true)
                {
                    Kind = kindId,
                    LootCrate = kind?.LootCrate,
                    Back = -building.Front,
                };
                up.Rooms.Add(room);
                if (kind != null)
                    CFRoomDresser.Dress(up, room, kind, level.Doorways, upHung, random, clear, LegendOf(legends, kind));
            }
        }
    }

    /// <summary>The legend a kind's layout is read with, if it has a layout and the legend was given.</summary>
    private static CFBuildingPlanLegendPrototype? LegendOf(
        IReadOnlyDictionary<string, CFBuildingPlanLegendPrototype>? legends,
        CFSiteRoomPrototype kind)
    {
        return kind.Layouts.Count > 0 && legends != null && legends.TryGetValue(kind.LayoutLegend.Id, out var legend)
            ? legend
            : null;
    }

    /// <summary>Rubble last on the ground floor, so nothing is set on top of it, and none where the way must stay clear.</summary>
    private static void Rubble(CFHousesGenerator gen, Building building, CFSiteShape shape, System.Random random)
    {
        if (gen.Rubble.Count == 0)
            return;

        var clear = building.Clear.GetValueOrDefault(0);
        foreach (var tile in CFSiteTiles.Sorted(building.Inside))
        {
            if (!shape.Occupied.Contains(tile) && clear?.Contains(tile) != true && random.NextDouble() < gen.RubbleChance)
                shape.Place(tile, gen.Rubble[random.Next(gen.Rubble.Count)], solid: false);
        }
    }

    /// <summary>An outer wall tile with wall on both sides along one line: not a corner, and not where an inner wall meets it.</summary>
    private static bool Straight(Building building, Vector2i tile)
    {
        bool Wall(Vector2i t) => building.Walls.Contains(t) || t == building.Door;
        var east = Wall(tile + new Vector2i(1, 0));
        var west = Wall(tile - new Vector2i(1, 0));
        var north = Wall(tile + new Vector2i(0, 1));
        var south = Wall(tile - new Vector2i(0, 1));
        // Where an inner wall meets this one. A doorway at the inner wall's end counts as that wall, or the tile beside
        // its door could fall and leave the door standing in a hole.
        foreach (var side in CFSiteTiles.Cardinal)
        {
            var next = tile + side;
            if (building.InnerWalls.Contains(next) || next != building.Door && building.Doorways.Contains(next))
                return false;
        }

        return east && west && !north && !south || north && south && !east && !west;
    }

    /// <summary>Trees, bushes and rocks on open ground: off the streets and away from the walls.</summary>
    private static void Scatter(
        CFHousesGenerator gen,
        CFSiteShape shape,
        List<Vector2i> yard,
        HashSet<Vector2i> footprints,
        HashSet<Vector2i> streets,
        System.Random random)
    {
        foreach (var scatter in gen.Yard)
        {
            if (scatter.Entities.Count == 0)
                continue;

            foreach (var tile in yard)
            {
                if (shape.Occupied.Contains(tile) || random.NextDouble() >= scatter.Chance)
                    continue;

                var clear = true;
                for (var dx = -2; dx <= 2 && clear; dx++)
                {
                    for (var dy = -2; dy <= 2 && clear; dy++)
                    {
                        var near = tile + new Vector2i(dx, dy);
                        if (footprints.Contains(near) || Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1 && streets.Contains(near))
                            clear = false;
                    }
                }

                if (!clear || scatter.Solid && !shape.SafeToBlock(tile))
                    continue;

                shape.Place(tile, scatter.Entities[random.Next(scatter.Entities.Count)], scatter.Solid);
            }
        }
    }

    /// <summary>Whether the tile is in the box, its right and top edges left out.</summary>
    private static bool In(Box2i box, Vector2i tile)
    {
        return tile.X >= box.Left && tile.X < box.Right && tile.Y >= box.Bottom && tile.Y < box.Top;
    }

    private static void AddRect(HashSet<Vector2i> tiles, Box2i box)
    {
        for (var x = box.Left; x < box.Right; x++)
        {
            for (var y = box.Bottom; y < box.Top; y++)
            {
                tiles.Add(new Vector2i(x, y));
            }
        }
    }
}
