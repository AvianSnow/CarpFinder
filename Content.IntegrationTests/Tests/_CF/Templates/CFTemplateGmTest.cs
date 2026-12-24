using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.CF.Detection;
using Content.Client.CF.Templates;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.IntegrationTests.Tests.CF.UserInterface;
using Content.Server.Administration.Managers;
using ServerTemplateEui = Content.Server.CF.Templates.CFTemplateEui;
using Content.Server.EUI;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Detection;
using Content.Shared.CF.Party;
using Content.Shared.CF.Templates;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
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

    // A property, not a field: the YAML linter checks ProtoId fields, and test prototypes are not in Resources.
    private static ProtoId<CFMonsterTemplatePrototype> Look => "TemplateTestLook";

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

    private ServerTemplateEui Open(EntityUid creature)
    {
        var eui = new ServerTemplateEui(creature);
        Server.ResolveDependency<EuiManager>().OpenEui(eui, Pair.Player!);
        return eui;
    }

    private bool HasVerb(EntityUid target, EntityUid user)
    {
        var text = Loc.GetString("cf-template-verb");
        return SEntMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(Verb)).Any(v => v.Text == text);
    }

    [Test]
    public async Task OnlyAnAdminSeesTheVerbAndOnlyOnAMonster()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var gm = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(0, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, gm);
            var beast = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(1, 0));
            var hero = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(2, 0));
            SEntMan.EnsureComponent<CFPlayerCharacterComponent>(hero);

            Assert.Multiple(() =>
            {
                Assert.That(HasVerb(beast, gm), "An admin gets Templates... on a monster.");
                Assert.That(HasVerb(hero, gm), Is.False, "Not on a player character.");
            });

            Server.ResolveDependency<IAdminManager>().DeAdmin(Pair.Player!);
            Assert.That(HasVerb(beast, gm), Is.False, "Not for a player who is not an admin.");
        });
    }

    [Test]
    public async Task TickingAddsAndUntickingRemoves()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(0, 0));
            var templates = SEntMan.System<CFMonsterTemplateSystem>();
            var eui = Open(beast);

            eui.HandleMessage(new CFTemplateSetMessage("Elite", true));
            Assert.That(templates.Of(beast), Is.EquivalentTo(new[] { new ProtoId<CFMonsterTemplatePrototype>("Elite") }));
            var state = (CFTemplateEuiState) eui.GetNewState();
            Assert.Multiple(() =>
            {
                Assert.That(state.Rows.Single(r => r.Id == "Elite").On);
                Assert.That(state.Rows.Single(r => r.Id == "Weak").Refusal, Is.Not.Null, "Weak does not fit beside Elite.");
                Assert.That(state.Rows.Any(r => r.Id.Contains("Test")), Is.False, "Test templates are not offered.");
                Assert.That(state.Level, Is.EqualTo(2));
            });

            eui.HandleMessage(new CFTemplateSetMessage("Elite", false));
            Assert.That(templates.Of(beast), Is.Empty);
        });
    }

    [Test]
    public async Task ANonAdminMessageIsRefused()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(0, 0));
            var eui = Open(beast);
            Server.ResolveDependency<IAdminManager>().DeAdmin(Pair.Player!);

            eui.HandleMessage(new CFTemplateSetMessage("Elite", true));
            Assert.That(SEntMan.System<CFMonsterTemplateSystem>().Of(beast), Is.Empty);
        });
    }

    [Test]
    public async Task ADeadCreatureStaysDead()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var beast = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(0, 0));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(beast);
            combat.CurrentHp = 0;
            SEntMan.System<MobStateSystem>().ChangeMobState(beast, MobState.Dead);
            var eui = Open(beast);

            eui.HandleMessage(new CFTemplateSetMessage("Elite", true));
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.System<CFMonsterTemplateSystem>().Of(beast), Has.Count.EqualTo(1));
                Assert.That(SEntMan.System<MobStateSystem>().IsDead(beast));
                Assert.That(combat.CurrentHp, Is.Zero);
            });
        });
    }

    [Test]
    [TestCase(1280, 800)]
    [TestCase(1024, 640)]
    public async Task TheWindowFitsASmallScreen(int width, int height)
    {
        CFTemplateWindow window = null!;
        var outside = new List<string>();
        await Client.WaitPost(() =>
        {
            window = new CFTemplateWindow();
            window.OpenCentered();
            window.SetSize = new Vector2(width, height);
            LayoutContainer.SetPosition(window, Vector2.Zero);
            var rows = new List<CFTemplateRow>();
            foreach (var template in CProtoMan.EnumeratePrototypes<CFMonsterTemplatePrototype>())
            {
                if (!template.ID.Contains("Test"))
                    rows.Add(new CFTemplateRow(template.ID, Loc.GetString(template.Name), Loc.GetString(template.Description),
                        template.ID == "Zombie", template.ID == "Skeleton" ? Loc.GetString("cf-template-refuse-excludes") : null));
            }

            window.SetState(new CFTemplateEuiState(NetEntity.Invalid, "a very long creature name for a window", 4, rows,
                "AC 18, 60/80 HP, Fort +9, Ref +7, Will +5"));
        });

        try
        {
            await Pair.RunTicksSync(3);
            await Client.WaitPost(() =>
                CFSmallScreenTest.FindOutside(window, UIBox2.FromDimensions(window.GlobalPosition, window.Size), "templates", outside));
        }
        finally
        {
            await Client.WaitPost(() => window.Close());
        }

        Assert.That(outside, Is.Empty, $"At {width} by {height}, cut off:\n{string.Join("\n", outside)}");
    }

    [Test]
    public async Task TheTintAndStealthShareTheColour()
    {
        var map = await CFDevMap.Load(Pair, Footprint);
        var beast = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            beast = SEntMan.SpawnAttachedTo("CFTemplateLookTestBeast", map.Local(0, 0));
            SEntMan.EnsureComponent<CFStealthComponent>(beast);
        });
        await Pair.RunTicksSync(10);

        // It was hidden from this player when the GM templated it.
        await Client.WaitPost(() =>
        {
            var local = ToClientUid(beast);
            CEntMan.GetComponent<CFStealthComponent>(local).ClientAlpha = 0.35f;
            CEntMan.System<SpriteSystem>().SetColor(local, Color.White.WithAlpha(0.35f));
        });
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<CFMonsterTemplateSystem>().Add(beast, Look)));
        await Pair.RunTicksSync(10);

        // Then seen: stealth draws it again, and keeps the tint.
        await Client.WaitAssertion(() =>
        {
            var local = ToClientUid(beast);
            CEntMan.GetComponent<CFStealthComponent>(local).ClientAlpha = 0.6f;
            CEntMan.System<CFStealthVisualsSystem>().FrameUpdate(0f);
            var color = ClientColor(beast);
            var alpha = CEntMan.GetComponent<CFStealthComponent>(local).ClientAlpha;
            Assert.Multiple(() =>
            {
                Assert.That(color.R, Is.EqualTo(0f).Within(0.01f), "Stealth keeps the blue tint.");
                Assert.That(color.B, Is.EqualTo(1f).Within(0.01f));
                Assert.That(color.A, Is.EqualTo(alpha * 0.5f).Within(0.01f), "Both fades together.");
            });
        });

        await Server.WaitAssertion(() => Assert.That(SEntMan.System<CFMonsterTemplateSystem>().Remove(beast, Look)));
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var local = ToClientUid(beast);
            var alpha = CEntMan.GetComponent<CFStealthComponent>(local).ClientAlpha;
            Assert.That(ClientColor(beast).A, Is.EqualTo(alpha).Within(0.01f),
                "Untemplated, it is as faint as stealth says, not as faint as it was when templated.");
        });
    }
}
