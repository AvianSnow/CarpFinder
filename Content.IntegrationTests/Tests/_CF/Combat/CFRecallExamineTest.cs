using System.Collections.Generic;
using System.Linq;
using Content.Client.CF.Examine;
using Content.Client.Examine;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Recall;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.Combat;

/// <summary>Examining a foe recalls knowledge of it and shows that in the examine popup.</summary>
[TestFixture]
public sealed class CFRecallExamineTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 3, 2);

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFExamineRecallHero
  components:
  - type: CFCombatant
    level: 1
    armorClass: 10
    maxHp: 200
    currentHp: 200
  - type: CFAbilityScore
  - type: CFFaction
    faction: Neutral
  # The headless client has no viewport, so stock would take everything for off screen and close the popup.
  - type: Examiner
    skipChecks: true

- type: entity
  parent: CFExamineRecallHero
  id: CFExamineRecallFoe
  components:
  - type: CFFaction
    faction: Monster
";

    [Test]
    public async Task TheExamineRequestRollsRecall()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default;
        EntityUid foe = default;
        await Server.WaitPost(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFExamineRecallHero", map.Local(0, 0));
            foe = SEntMan.SpawnAttachedTo("CFExamineRecallFoe", map.Local(1, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });
        await Pair.RunTicksSync(30);

        await Client.WaitPost(() =>
            CEntMan.System<ExamineSystem>().DoExamine(CEntMan.GetEntity(SEntMan.GetNetEntity(foe))));
        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<CFRecallMemoryComponent>(hero).Reports.ContainsKey(foe)));
        await Client.WaitAssertion(() =>
            Assert.That(Descendants(Client.ResolveDependency<IUserInterfaceManager>().ModalRoot)
                .OfType<CFRecallPanel>().Count(), Is.EqualTo(1)));
    }

    [Test]
    public async Task ARecallByAnotherRouteOpensTheSamePopup()
    {
        var map = await CFDevMap.Load(Pair, Footprint, avoidStructures: true);
        EntityUid hero = default;
        EntityUid foe = default;
        await Server.WaitPost(() =>
        {
            hero = SEntMan.SpawnAttachedTo("CFExamineRecallHero", map.Local(0, 0));
            foe = SEntMan.SpawnAttachedTo("CFExamineRecallFoe", map.Local(1, 0));
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, hero);
        });
        // The popup opens beside the creature, so the client's eye has to be on its map first.
        await Pair.RunTicksSync(30);
        await Server.WaitPost(() => SEntMan.System<CFManeuverSystem>().TryRecall(hero, foe, free: true));
        await Pair.RunTicksSync(30);

        await Client.WaitAssertion(() =>
            Assert.That(Descendants(Client.ResolveDependency<IUserInterfaceManager>().ModalRoot)
                .OfType<CFRecallPanel>().Count(), Is.EqualTo(1)));
    }

    [Test]
    public async Task ThePanelGroupsChipsUnderTheirRows()
    {
        await Client.WaitAssertion(() =>
        {
            var facts = new CFRecallFacts { Level = 6, ExactLevel = true, ArmorClass = 23 };
            facts.Defenses.Add(new CFRecallDefense { Kind = CFRecallDefenseKind.Weakness, Label = "fire", DamageType = "Fire", Amount = 5 });
            facts.Defenses.Add(new CFRecallDefense { Kind = CFRecallDefenseKind.Resistance, Label = "slashing", DamageType = "Slashing", Amount = 5 });
            facts.Defenses.Add(new CFRecallDefense { Kind = CFRecallDefenseKind.Immunity, Label = "cold", DamageType = "Cold" });
            var report = new CFRecallReport();
            report.Facts.Add(facts);

            var texts = Texts(new CFRecallPanel(report, false, Client.ProtoMan));
            Assert.That(texts, Is.SupersetOf(new[] { "Weak to", "Fire 5", "Resists", "Slashing 5", "Immune to", "Cold" }));
            Assert.That(texts.IndexOf("Fire 5"), Is.InRange(texts.IndexOf("Weak to"), texts.IndexOf("Resists")));

            var failed = Texts(new CFRecallPanel(new CFRecallReport { Failed = true }, false, Client.ProtoMan));
            Assert.That(failed, Does.Not.Contain("Weak to"));
        });
    }

    [Test]
    public async Task LongChipsStayInsideThePopup()
    {
        await Client.WaitAssertion(() =>
        {
            var facts = new CFRecallFacts { Level = 10, ExactLevel = true, ArmorClass = 30 };
            facts.Defenses.Add(new CFRecallDefense
            {
                Kind = CFRecallDefenseKind.Immunity,
                Label = "nonmagical all damage except force, spirit, vitality, and more besides",
            });
            var report = new CFRecallReport();
            report.Facts.Add(facts);
            var panel = new CFRecallPanel(report, false, Client.ProtoMan);
            var root = Client.ResolveDependency<IUserInterfaceManager>().RootControl;
            root.AddChild(panel);
            panel.Measure(new System.Numerics.Vector2(2000, 2000));

            // The examine popup is 400 wide at most.
            Assert.That(panel.DesiredSize.X, Is.LessThanOrEqualTo(400));
            root.RemoveChild(panel);
        });
    }

    private static List<string> Texts(Control root)
    {
        return Descendants(root)
            .Select(c => c switch { Label l => l.Text, RichTextLabel r => r.GetMessage(), _ => null })
            .OfType<string>()
            .ToList();
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;

            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
