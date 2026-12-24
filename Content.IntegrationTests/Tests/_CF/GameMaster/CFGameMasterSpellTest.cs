#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Server.CF.GameMaster;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Party;
using Content.Shared.CF.Spells;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.CF.GameMaster;

/// <summary>Spells a GM grants from the panel: a caster learns them, anyone else casts them at will.</summary>
[TestFixture]
public sealed class CFGameMasterSpellTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly Box2i Footprint = new(-1, -1, 3, 1);

    private CFDevMap _map = default!;

    private CFGameMasterSystem Gm => SEntMan.System<CFGameMasterSystem>();

    private EntityUid Hero(CFCharacterBuildData build)
    {
        var hero = SEntMan.SpawnAttachedTo("MobHuman", _map.Local(0, 0));
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCFBuild(build));
        SEntMan.EnsureComponent<CFPlayerCharacterComponent>(hero);
        return hero;
    }

    private static CFCharacterBuildData Fighter() => new()
    {
        Background = "cf-background-acrobat",
        Class = "Fighter",
        ClassChoices = new() { "FighterStrength", "FighterAthletics" },
    };

    private static CFCharacterBuildData Wizard() => new()
    {
        Background = "cf-background-acrobat",
        Class = "Wizard",
        ClassChoices = new() { "SchoolBattleMagic", "ThesisSpellBlending" },
    };

    private Entity<CFSpellComponent>? SpellAction(EntityUid hero, string spell)
    {
        foreach (var action in SEntMan.System<SharedActionsSystem>().GetActions(hero))
        {
            if (SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "CF" + spell
                && SEntMan.TryGetComponent(action.Owner, out CFSpellComponent? data))
            {
                return (action.Owner, data);
            }
        }

        return null;
    }

    [Test]
    public async Task ACasterLearnsItIntoTheMainEntry()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Wizard());
            Assert.That(Gm.GrantSpell(hero, "Grease"), Is.True);

            var main = CFCastingEntries.Main(SEntMan.GetComponent<CFSpellbookComponent>(hero));
            Assert.That(main, Is.Not.Null);
            Assert.That(main!.Repertoire.Select(s => s.Id), Does.Contain("Grease"), "It can be prepared from now on.");
            Assert.That(SpellAction(hero, "Grease"), Is.Not.Null);
        });
    }

    [Test]
    public async Task ANonCasterGetsItAtWill()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Fighter());
            Assert.That(Gm.GrantSpell(hero, "Light"), Is.True);

            var action = SpellAction(hero, "Light");
            Assert.That(action, Is.Not.Null);
            Assert.That(SEntMan.System<CFSpellSystem>().HasSlot(hero, action!.Value), Is.True, "Nothing to pay with, nothing to run out of.");
        });
    }

    [Test]
    public async Task AnUnknownSpellIsRefused()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Fighter());
            Assert.That(Gm.GrantSpell(hero, "NoSuchSpell"), Is.False);

            var dummy = SEntMan.SpawnAttachedTo("CFTrainingDummy", _map.Local(1, 0));
            Assert.That(Gm.GrantSpell(dummy, "Light"), Is.False, "Only a player character.");
        });
    }

    [Test]
    public async Task AnEditDropsGrantedSpells()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Fighter());
            Gm.GrantSpell(hero, "Light");

            var edited = SEntMan.GetComponent<CFExperienceComponent>(hero).Build!.Clone();
            edited.Background = "cf-background-acolyte";
            Assert.That(Gm.TryApplyBuild(hero, edited, "Human", out var body), Is.EqualTo(CFGmEditResult.Applied));
            Assert.That(SpellAction(body, "Light"), Is.Null, "A granted spell is not part of the build, as the panel warns.");
        });
    }
}
