using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CF.Outdoors;
using Content.Server.CF.ZLevels.Core;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.CF.ZLevels.Core.EntitySystems;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.CF.ZLevels;

/// <summary>
/// What a player walking over ramps sees, frame by frame: the camera of a real client, holding a move key, drawn at
/// several frames a tick as a real screen does.
/// </summary>
[TestFixture]
public sealed class CFZRampSmoothnessTest : GameTest
{
    private const int FramesPerTick = 4;
    private const int Half = 8;

    /// <summary>How much further, in tiles, the camera may move in one frame than in the last.</summary>
    private const float MaxJerk = 0.045f;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private SharedMapSystem Maps => SEntMan.System<SharedMapSystem>();

    private readonly List<Frame> _frames = new();

    private readonly record struct Frame(uint Tick, int Sub, int Level, Vector2 Pos, Vector2 Camera, Vector2 Sprite, int Seen, bool Weightless,
        float Speed, float Height);

    private Entity<MapGridComponent> Level(System.Func<int, int, bool> floor)
    {
        var map = Maps.CreateMap(out var id);
        SEntMan.System<CFOutdoorsSystem>().ApplySkyWorld(map);
        var grid = Maps.CreateGridEntity(id);
        var gravity = SEntMan.EnsureComponent<GravityComponent>(grid);
        gravity.Inherent = gravity.Enabled = true;
        var plating = Server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        for (var x = -Half; x <= Half; x++)
        {
            for (var y = -Half; y <= Half; y++)
            {
                if (floor(x, y))
                    Maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(plating.TileId));
            }
        }

        return grid;
    }

    private async Task Key(BoundKeyFunction key, BoundKeyState state)
    {
        await Client.WaitPost(() =>
        {
            var input = Client.ResolveDependency<IInputManager>();
            var timing = Client.ResolveDependency<IGameTiming>();
            var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction,
                input.NetworkBindMap.KeyFunctionID(key)) { State = state };
            CEntMan.System<InputSystem>().HandleInputCommand(Client.Session, key, message);
        });
    }

    /// <summary>Runs ticks, drawing several frames after each, and notes what each frame would show.</summary>
    private async Task Watch(EntityUid hero, int ticks)
    {
        var net = SEntMan.GetNetEntity(hero);
        for (var i = 0; i < ticks; i++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                var timing = Client.ResolveDependency<IGameTiming>();
                var uid = CEntMan.GetEntity(net);
                var seen = 0;
                var ramps = CEntMan.AllEntityQueryEnumerator<CFZLevelHighGroundComponent, TransformComponent>();
                while (ramps.MoveNext(out _, out var rampXform))
                {
                    if (rampXform.MapID != MapId.Nullspace)
                        seen++;
                }

                for (var sub = 1; sub <= FramesPerTick; sub++)
                {
                    timing.TickRemainder = timing.TickPeriod * ((sub - 0.5f) / FramesPerTick);
                    CEntMan.FrameUpdate((float) timing.TickPeriod.TotalSeconds / FramesPerTick);

                    var eye = CEntMan.GetComponent<EyeComponent>(uid).Eye;
                    var xform = CEntMan.GetComponent<TransformComponent>(uid);
                    var level = CEntMan.GetComponent<CFZMapComponent>(xform.MapUid!.Value).Depth;
                    var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
                    var pos = CEntMan.System<SharedTransformSystem>().GetWorldPosition(xform);
                    var lift = new Vector2(0f, level * CFSharedZLevelsSystem.ZLevelOffset);
                    _frames.Add(new Frame(timing.CurTick.Value, sub, level, pos,
                        eye.Position.Position + eye.Offset + lift,
                        pos + sprite.Offset + lift,
                        seen, CEntMan.System<SharedGravitySystem>().IsWeightless(uid),
                        CEntMan.GetComponent<MovementSpeedModifierComponent>(uid).SprintSpeedModifier,
                        CEntMan.GetComponent<CFZPhysicsComponent>(uid).LocalPosition));
                }

                timing.TickRemainder = System.TimeSpan.Zero;
            });
        }
    }

    /// <summary>
    /// Up a ramp and down the other way. Each case predicts so many ticks further ahead of the server than usual, which
    /// is what a slow connection does.
    /// </summary>
    [TestCase(1, false)]
    [TestCase(5, false)]
    [TestCase(5, true)]
    public async Task WalkingOverARampIsDrawnEvenly(int bias, bool diagonal)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CVars.NetPredictTickBias, bias));
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CVars.NetPVS, true); // the pool turns it off
            var low = Level((_, _) => true);
            var high = Level((_, y) => y >= 1);
            var levels = SEntMan.System<CFZLevelsSystem>();
            var network = levels.CreateMapNetwork();
            Assert.That(levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int>
            {
                { SEntMan.GetComponent<TransformComponent>(low).MapUid!.Value, 0 },
                { SEntMan.GetComponent<TransformComponent>(high).MapUid!.Value, 1 },
            }));

            for (var x = -Half; x <= Half; x++)
            {
                SEntMan.SpawnAtPosition("CFZLevelStairsDirtCliff", Maps.GridTileToLocal(low.Owner, low.Comp, new Vector2i(x, 0)));
            }

            hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(low.Owner, low.Comp, new Vector2i(0, -2)));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(30);
        _frames.Clear();
        await Key(EngineKeyFunctions.MoveUp, BoundKeyState.Down);
        if (diagonal)
            await Key(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
        await Watch(hero, 60);
        await Key(EngineKeyFunctions.MoveUp, BoundKeyState.Up);
        if (diagonal)
            await Key(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
        await Watch(hero, 15);
        await Key(EngineKeyFunctions.MoveDown, BoundKeyState.Down);
        if (diagonal)
            await Key(EngineKeyFunctions.MoveLeft, BoundKeyState.Down);
        await Watch(hero, 60);
        await Key(EngineKeyFunctions.MoveDown, BoundKeyState.Up);
        if (diagonal)
            await Key(EngineKeyFunctions.MoveLeft, BoundKeyState.Up);
        await Watch(hero, 15);

        Assert.That(_frames.Any(f => f.Level == 1) && _frames[^1].Level == 0, "It walked up the ramp and down again.");

        // One line for each kind of fault, with how often it came: a fault lasts for many frames.
        var faults = new Dictionary<string, (int Count, string First)>();
        void Expect(bool holds, string rule, string found)
        {
            if (!holds)
                faults[rule] = faults.TryGetValue(rule, out var old) ? (old.Count + 1, old.First) : (1, found);
        }

        for (var i = 2; i < _frames.Count; i++)
        {
            var (before, last, now) = (_frames[i - 2], _frames[i - 1], _frames[i]);
            var step = now.Camera - last.Camera;
            var lastStep = last.Camera - before.Camera;
            var at = $"tick {now.Tick} frame {now.Sub}, level {now.Level}, y {now.Pos.Y:F2}";

            Expect(now.Seen == 2 * Half + 1, "The level left behind stays in view.", $"{now.Seen} ramps at {at}");
            Expect(!now.Weightless, "A ramp is ground to stand on.", at);
            Expect((now.Sprite - now.Camera).Length() < 0.005f, "The camera stays on the body.",
                $"{now.Sprite - now.Camera} at {at}");
            Expect((step - lastStep).Length() < MaxJerk, "The camera moves evenly.",
                $"{lastStep} then {step} at {at}");
        }

        Assert.That(faults.Select(f => $"{f.Key} {f.Value.Count} frames, first {f.Value.First}"), Is.Empty);
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CVars.NetPredictTickBias, 1));
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.NetPVS, false));
    }

    /// <summary>
    /// A path one tile wide with ramps all along both sides, and a walker who weaves along it and brushes them. In a
    /// valley the ramps climb away from the path, on a ridge they fall away from it. Neither the height nor the pace may
    /// change for touching a ramp's edge.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task BrushingTheRampsOfANarrowPathChangesNothing(bool ridge)
    {
        EntityUid hero = default;
        await Server.WaitPost(() =>
        {
            var low = Level((_, _) => true);
            var high = Level((x, _) => ridge ? x == 0 : System.Math.Abs(x) >= 2);
            var levels = SEntMan.System<CFZLevelsSystem>();
            var network = levels.CreateMapNetwork();
            Assert.That(levels.TryAddMapsIntoNetwork(network, new Dictionary<EntityUid, int>
            {
                { SEntMan.GetComponent<TransformComponent>(low).MapUid!.Value, 0 },
                { SEntMan.GetComponent<TransformComponent>(high).MapUid!.Value, 1 },
            }));

            // A quarter turn climbs west, the other way east.
            for (var y = -Half; y <= Half; y++)
            {
                foreach (var side in new[] { -1, 1 })
                {
                    var ramp = SEntMan.SpawnAtPosition("CFZLevelStairsDirtCliff", Maps.GridTileToLocal(low.Owner, low.Comp, new Vector2i(side, y)));
                    var west = side < 0 != ridge;
                    SEntMan.System<SharedTransformSystem>().SetLocalRotation(ramp, Angle.FromDegrees(west ? 90 : -90));
                }
            }

            var path = ridge ? high : low;
            hero = SEntMan.SpawnAtPosition("MobHuman", Maps.GridTileToLocal(path.Owner, path.Comp, new Vector2i(0, -Half + 1)));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });

        await Pair.RunTicksSync(30);
        _frames.Clear();
        await Watch(hero, 1);
        var start = _frames[0];
        var middle = start.Pos.X;

        // Holds up, and leans right and left by turns, turning back at the edge of the path.
        var lean = EngineKeyFunctions.MoveRight;
        await Key(EngineKeyFunctions.MoveUp, BoundKeyState.Down);
        await Key(lean, BoundKeyState.Down);
        for (var i = 0; i < 100 && _frames[^1].Pos.Y < Half - 1; i++)
        {
            await Watch(hero, 1);
            var off = _frames[^1].Pos.X - middle;
            if (lean == EngineKeyFunctions.MoveRight ? off < 0.5f : off > -0.5f)
                continue;

            await Key(lean, BoundKeyState.Up);
            lean = lean == EngineKeyFunctions.MoveRight ? EngineKeyFunctions.MoveLeft : EngineKeyFunctions.MoveRight;
            await Key(lean, BoundKeyState.Down);
        }

        await Key(EngineKeyFunctions.MoveUp, BoundKeyState.Up);
        await Key(lean, BoundKeyState.Up);

        var lift = _frames.Max(f => System.Math.Abs(f.Height)) * CFSharedZLevelsSystem.ZLevelOffset;
        var jerk = 0f;
        for (var i = 2; i < _frames.Count; i++)
        {
            jerk = System.Math.Max(jerk, (_frames[i].Camera - 2 * _frames[i - 1].Camera + _frames[i - 2].Camera).Length());
        }

        var report = $"reached y {_frames[^1].Pos.Y:F1} in {_frames.Count / FramesPerTick} ticks, {_frames.Max(f => System.Math.Abs(f.Pos.X - middle)):F2} off the middle, " +
                     $"levels {string.Join("/", _frames.Select(f => f.Level).Distinct())}, pace {_frames.Min(f => f.Speed / start.Speed):F2}, lift {lift:F3}, jerk {jerk:F3}";
        TestContext.Out.WriteLine(report);
        Assert.Multiple(() =>
        {
            Assert.That(_frames.Max(f => System.Math.Abs(f.Pos.X - middle)), Is.GreaterThan(0.52f), $"It came over the edge of a ramp: {report}");
            Assert.That(_frames.All(f => f.Level == start.Level), $"It stays on its level: {report}");
            Assert.That(_frames.All(f => f.Speed / start.Speed > 0.9f), $"It keeps its pace: {report}");
            Assert.That(lift, Is.LessThan(0.02f), $"The camera does not bob: {report}");
            Assert.That(jerk, Is.LessThan(MaxJerk), $"The camera moves evenly: {report}");
        });
    }
}
