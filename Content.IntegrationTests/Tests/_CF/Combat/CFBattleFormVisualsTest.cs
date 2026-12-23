using System.Linq;
using Content.Client.CF.Hud;
using Content.Client.CF.Spells;
using Content.Shared.Humanoid;
using Content.Shared.Hands.EntitySystems;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Spells;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>What a client sees of a battle form: the animal in place of the body, and its name for the HUD.</summary>
[TestFixture]
[TestOf(typeof(CFBattleFormSystem))]
public sealed class CFBattleFormVisualsTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);
    private const byte Cat = 5;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFFormVisualsHero
  components:
  - type: CFCombatant
    level: 3
    armorClass: 12
    maxHp: 30
    currentHp: 30
  - type: CFAbilityScore
  - type: CFCombatOptions
";

    [Test]
    public async Task WerewolfRestoresOnlyAttachedLayersAndCanDespawnInHybridForm()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var wolf = EntityUid.Invalid;
        var local = EntityUid.Invalid;
        await Server.WaitPost(() => wolf = SEntMan.SpawnAttachedTo("CFMobWerewolf", map.Local(0, 0)));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            local = ToClientUid(wolf);
            var visuals = CEntMan.System<CFBattleFormVisualsSystem>();
            visuals.FrameUpdate(0f);
            var hidden = CEntMan.GetComponent<CFBattleFormHiddenComponent>(local);
            Assert.That(hidden.Hidden, Is.Not.Empty);
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = CEntMan.GetComponent<SpriteComponent>(local);
            var layer = sprites.AddLayer((local, sprite), CEntMan.GetComponent<CFWerewolfComponent>(local).Wolf);
            visuals.FrameUpdate(0f);
            sprites.RemoveLayer((local, sprite), layer);
        });
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFWoodlandMonsterSystem>().ChangeShape(wolf, CFWerewolfShape.Human)));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            CEntMan.System<CFBattleFormVisualsSystem>().FrameUpdate(0f);
            Assert.That(CEntMan.HasComponent<CFBattleFormHiddenComponent>(local), Is.False);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(local).AllLayers.Any(l => l.Visible));
        });
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CFWoodlandMonsterSystem>().ChangeShape(wolf, CFWerewolfShape.Hybrid)));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            CEntMan.System<CFBattleFormVisualsSystem>().FrameUpdate(0f);
            Assert.That(CEntMan.HasComponent<CFBattleFormHiddenComponent>(local));
        });
        await Server.WaitPost(() => SEntMan.DeleteEntity(wolf));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(CEntMan.EntityExists(local), Is.False));
    }

    [Test]
    public async Task AnthropomorphicShapeChangesTheVisibleBodyAndRestoresIt()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var hero = EntityUid.Invalid;
        var sword = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFFormVisualsHero", map.Local(0, 0));
            sword = SEntMan.SpawnAttachedTo("CFLongsword", map.Local(0, 0));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(hero, sword));
        });
        await Pair.RunTicksSync(10);

        PrototypeLayerData Head()
        {
            var uid = ToClientUid(hero);
            var sprites = CEntMan.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet(uid, HumanoidVisualLayers.Head, out var index, false));
            Assert.That(sprites.TryGetLayer(uid, index, out var layer, false));
            return layer!.ToPrototypeData();
        }

        PrototypeLayerData original = null;
        string name = null;
        await Client.WaitAssertion(() =>
        {
            original = Head();
            name = CEntMan.GetComponent<MetaDataComponent>(ToClientUid(hero)).EntityName;
        });
        foreach (var (mode, ancestry) in new[]
        {
            (8, "Human"), (9, "Dwarf"), (10, "Elf"), (11, "Goblin"), (12, "Halfling"), (13, "Orc"), (14, "Human"),
        })
        {
            await Server.WaitPost(() =>
            {
                var action = SEntMan.Spawn("CFUntamedForm", MapCoordinates.Nullspace);
                var spell = SEntMan.GetComponent<CFBattleFormSpellComponent>(action);
                SEntMan.System<CFBattleFormSystem>().Apply(hero, spell, spell.Forms.Single(f => f.Mode == mode), 5);
            });
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.GetComponent<MetaDataComponent>(ToClientUid(hero)).EntityName, Is.EqualTo(name));
                Assert.That(CEntMan.System<SharedHandsSystem>().IsHolding(ToClientUid(hero), ToClientUid(sword)));
                var look = CEntMan.GetComponent<CFHumanoidLookComponent>(ToClientUid(hero));
                Assert.That(look.Ancestry, Is.EqualTo(ancestry));
                var seen = Head();
                Assert.That(seen.Visible, Is.True, ancestry);
                Assert.That(seen.State, Is.Not.Null.And.Not.Empty, ancestry);
                if (ancestry is "Goblin" or "Elf")
                    Assert.That((seen.RsiPath, seen.State, seen.Color), Is.Not.EqualTo((original.RsiPath, original.State, original.Color)), ancestry);
                var height = CEntMan.GetComponent<CFBodySizeComponent>(ToClientUid(hero)).Height;
                if (mode == 14)
                    Assert.That(height, Is.GreaterThan(1f));
                else if (ancestry is "Goblin" or "Halfling")
                    Assert.That(height, Is.LessThan(1f));
            });
            await Server.WaitPost(() => SEntMan.System<CFBattleFormSystem>().End(hero));
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.HasComponent<CFHumanoidLookComponent>(ToClientUid(hero)), Is.False);
                var restored = Head();
                Assert.That((restored.RsiPath, restored.State, restored.Color, restored.Visible),
                    Is.EqualTo((original.RsiPath, original.State, original.Color, original.Visible)));
            });
        }
    }

    [Test]
    public async Task ACasterLooksLikeTheAnimalAndThenLikeItselfAgain()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var hero = EntityUid.Invalid;
        await Server.WaitPost(() => hero = SEntMan.SpawnAttachedTo("CFFormVisualsHero", map.Local(0, 0)));
        await Pair.RunTicksSync(10);

        var before = 0;
        await Client.WaitPost(() =>
        {
            before = CEntMan.GetComponent<SpriteComponent>(ToClientUid(hero)).AllLayers.Count(layer => layer.Visible);
        });

        await Server.WaitPost(() =>
        {
            var action = SEntMan.Spawn("CFAnimalForm", MapCoordinates.Nullspace);
            var pick = new CFModeImmediateCastEvent(hero, Cat);
            SEntMan.EventBus.RaiseLocalEvent(action, ref pick);
        });
        await Pair.RunTicksSync(10);

        int during = 0;
        string state = null, label = null;
        await Client.WaitPost(() =>
        {
            var uid = ToClientUid(hero);
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var shown = sprite.AllLayers.Where(layer => layer.Visible).ToList();
            during = shown.Count;
            state = shown.Count == 1 ? shown[0].RsiState.Name : null;
            label = CFHudUiController.BattleFormLabel(CEntMan.GetComponent<CFBattleFormComponent>(uid));
        });

        await Server.WaitPost(() => SEntMan.System<CFBattleFormSystem>().End(hero));
        await Pair.RunTicksSync(10);

        var after = 0;
        await Client.WaitPost(() =>
        {
            after = CEntMan.GetComponent<SpriteComponent>(ToClientUid(hero)).AllLayers.Count(layer => layer.Visible);
        });

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.GreaterThan(1), "A human body is drawn in several layers.");
            Assert.That(during, Is.EqualTo(1), "Only the animal is drawn.");
            Assert.That(state, Is.EqualTo("cat"));
            Assert.That(label, Is.EqualTo("Animal Form: Cat"));
            Assert.That(after, Is.EqualTo(before), "The body comes back when the form ends.");
        });
    }

    /// <summary>A form with no sprite would leave the caster looking unchanged, so every one has to name a sprite that exists.</summary>
    [Test]
    public async Task EveryFormHasASpriteThatExists()
    {
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            Assert.Multiple(() =>
            {
                foreach (var proto in Client.ProtoMan.EnumeratePrototypes<Robust.Shared.Prototypes.EntityPrototype>())
                {
                    if (!proto.TryComp<CFBattleFormSpellComponent>(out var spell, CEntMan.ComponentFactory))
                        continue;

                    foreach (var form in spell.Forms)
                    {
                        if (form.Humanoid is { } humanoid)
                        {
                            var species = CFHumanoidFormVisualsSystem.BodySpecies(Client.ProtoMan.Index(humanoid));
                            Assert.That(Client.ProtoMan.HasIndex(Client.ProtoMan.Index(species).DollPrototype));
                            continue;
                        }

                        Assert.That(form.Sprite, Is.Not.Null, $"{proto.ID} {form.Name} has no sprite.");
                        if (form.Sprite != null)
                            Assert.That(sprites.GetState(form.Sprite), Is.Not.Null, $"{proto.ID} {form.Name}");
                    }
                }
            });
        });
    }
}
