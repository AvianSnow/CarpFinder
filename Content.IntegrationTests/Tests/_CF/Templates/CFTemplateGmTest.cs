using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Shared.CF.Templates;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Templates;

/// <summary>
/// What a GM and the players see of templates: the tint, fade and glow a template gives, drawn by the client and
/// taken off with it, and the GM's window.
/// </summary>
[TestFixture]
[TestOf(typeof(CFMonsterTemplateSystem))]
public sealed class CFTemplateGmTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFTemplateLookTestBeast
  name: look beast
  components:
  - type: CFCombatant
    level: 1
    armorClass: 15
    maxHp: 50
    currentHp: 50
    thinkingTimer: 0
  - type: CFAbilityScore
  - type: CFCombatOptions
  - type: CFFaction
    faction: Monster
  - type: CFParty
    party: ''

- type: entity
  parent: CFTemplateLookTestBeast
  id: CFTemplateLookTestLantern
  name: lantern beast
  components:
  - type: PointLight
    radius: 1.5
    color: '#00FF00'

- type: monsterTemplate
  id: TemplateTestLook
  name: cf-template-elite
  adjective: cf-template-test-blue
  description: cf-template-elite-desc
  look:
    color: '#0000FF'
    alpha: 0.5
    lightRadius: 3
    lightColor: '#FF0000'
";

    private static readonly ProtoId<CFMonsterTemplatePrototype> Look = "TemplateTestLook";

    private Color ClientColor(EntityUid server)
    {
        return CEntMan.GetComponent<SpriteComponent>(ToClientUid(server)).Color;
    }

    [Test]
    public async Task TheLookReachesTheClientAndComesOffWithTheTemplate()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var beast = EntityUid.Invalid;
        await Server.WaitPost(() => beast = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(0, 0)));
        await Pair.RunTicksSync(10);

        var own = Color.White;
        await Client.WaitPost(() => own = ClientColor(beast));

        await Server.WaitAssertion(() => Assert.That(SEntMan.System<CFMonsterTemplateSystem>().Add(beast, Look)));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var color = ClientColor(beast);
            Assert.Multiple(() =>
            {
                Assert.That(color.R, Is.EqualTo(0f).Within(0.01f));
                Assert.That(color.G, Is.EqualTo(0f).Within(0.01f));
                Assert.That(color.B, Is.EqualTo(own.B).Within(0.01f));
                Assert.That(color.A, Is.EqualTo(own.A * 0.5f).Within(0.01f));
            });
        });

        await Server.WaitAssertion(() => Assert.That(SEntMan.System<CFMonsterTemplateSystem>().Remove(beast, Look)));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(ClientColor(beast), Is.EqualTo(own)));
    }

    [Test]
    public async Task ATemplateGlowsAndALightOnlyGoesIfTheTemplateGaveIt()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var beast = EntityUid.Invalid;
        var lantern = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var templates = SEntMan.System<CFMonsterTemplateSystem>();
            var lights = SEntMan.System<SharedPointLightSystem>();

            beast = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(0, 0));
            Assert.That(lights.TryGetLight(beast, out _), Is.False);
            Assert.That(templates.Add(beast, Look));
            Assert.That(lights.TryGetLight(beast, out var given), "A lit template gives a light.");
            Assert.Multiple(() =>
            {
                Assert.That(given!.Radius, Is.EqualTo(3f));
                Assert.That(given.Color, Is.EqualTo(Color.FromHex("#FF0000")));
            });
            Assert.That(templates.Remove(beast, Look));

            lantern = SEntMan.SpawnAttachedTo("CFTemplateLookTestLantern", map.Local(1, 0));
            Assert.That(templates.Add(lantern, Look));
            Assert.That(templates.Remove(lantern, Look));
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var lights = SEntMan.System<SharedPointLightSystem>();
            Assert.That(lights.TryGetLight(beast, out _), Is.False, "Its light goes with it.");
            Assert.That(lights.TryGetLight(lantern, out var own), "Its own light stays.");
            Assert.Multiple(() =>
            {
                Assert.That(own!.Radius, Is.EqualTo(1.5f));
                Assert.That(own.Color, Is.EqualTo(Color.FromHex("#00FF00")));
            });
        });
    }
}
