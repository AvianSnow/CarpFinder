using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.CF;
using Content.Server.CF.Character;
using Content.Shared.Actions;
using Content.Shared.CF;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Preferences;
using Content.Shared.CF.Spells;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// The Free Archetype variant: an archetype feat slot at levels 2 and 4, what it offers, and the casting entry a
/// multiclass dedication adds beside the class's own.
/// </summary>
[TestFixture]
[TestOf(typeof(CFArchetypes))]
public sealed class CFArchetypeTest : GameTest
{
    private static readonly Box2i Footprint = new(-1, -1, 2, 2);

    private const string WizardEntry = "archetype:Wizard";
    private const string WitchEntry = "archetype:Witch";
    private const string SorcererEntry = "archetype:Sorcerer";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: CFArchetypeHero
  components:
  - type: CFCombatant
    level: 1
    maxHp: 10
    currentHp: 10
  - type: CFAbilityScore
  - type: CFExperience
";

    private CFDevMap _map = default!;

    /// <summary>A build with Intelligence and Charisma 2, which the three casting dedications ask for.</summary>
    private static CFCharacterBuildData Build(string cls, params CFAbility[] boosts)
    {
        var build = new CFCharacterBuildData { Class = cls };
        build.AncestryFreeBoosts.AddRange(boosts.Take(2));
        build.FreeBoosts.AddRange(boosts);
        return build;
    }

    private static CFCharacterBuildData Scholar(string cls)
    {
        return Build(cls, CFAbility.Intelligence, CFAbility.Charisma, CFAbility.Wisdom, CFAbility.Constitution);
    }

    private EntityUid Hero(CFCharacterBuildData build)
    {
        var hero = SEntMan.SpawnAttachedTo("CFArchetypeHero", _map.Local(0, 0));
        SEntMan.System<CFCharacterSpawnSystem>().ApplyBuild(hero, HumanoidCharacterProfile.DefaultWithSpecies().WithCFBuild(build));
        return hero;
    }

    /// <summary>Takes the next level with the picks <paramref name="pick"/> adds to a copy of the character's build.</summary>
    private void Level(EntityUid hero, Action<CFCharacterBuildData, string> pick = null)
    {
        var system = SEntMan.System<CFExperienceSystem>();
        var xp = SEntMan.GetComponent<CFExperienceComponent>(hero);
        system.AddXp(hero, CFExperienceComponent.XpPerLevel);
        if (pick == null)
        {
            Assert.That(system.TryLevelUp(hero));
            return;
        }

        var sent = xp.Build.Clone();
        pick(sent, xp.AncestryId);
        Assert.That(system.TryLevelUp(hero, sent));
    }

    /// <summary>Answers one of a feat's choices with the first answers it offers that are not taken yet.</summary>
    private void Answer(CFCharacterBuildData build, string ancestry, string featId, int choiceIndex, int firstSlot, int count = 1)
    {
        var choice = Server.ProtoMan.Index<CFFeatPrototype>(featId).Choices[choiceIndex];
        var offered = CFOptionChoices.Allowed(Server.ProtoMan, choice, build, ancestry, featId);
        Assert.That(offered, Has.Count.GreaterThanOrEqualTo(count), $"{featId} choice {choiceIndex} offers too little");
        for (var i = 0; i < count; i++)
        {
            build.OptionPicks.Add(new CFOptionPick { Source = featId, Slot = firstSlot + i, Value = offered[i] });
        }
    }

    private static void Name(CFCharacterBuildData build, string featId, string option)
    {
        build.OptionPicks.Add(new CFOptionPick { Source = featId, Slot = 0, Value = CFOptionChoices.NamedPrefix + option });
    }

    private List<Entity<CFSpellComponent>> Spells(EntityUid hero, string entry)
    {
        var result = new List<Entity<CFSpellComponent>>();
        foreach (var action in SEntMan.System<SharedActionsSystem>().GetActions(hero))
        {
            if (SEntMan.TryGetComponent(action, out CFSpellComponent spell) && spell.Entry == entry)
                result.Add((action, spell));
        }

        return result;
    }

    private int Dc(EntityUid hero, CFCastingEntry entry)
    {
        return CFCasting.Spellcasting(
            Server.ProtoMan,
            SEntMan.GetComponent<CFCombatantComponent>(hero),
            SEntMan.GetComponent<CFAbilityScoreComponent>(hero),
            entry).Dc;
    }

    private List<string> Offered(CFCharacterBuildData build, int level)
    {
        return CFLevelUp.FeatOptions(Server.ProtoMan, build, "Human", CFLevelSlot.ArchetypeFeat, level)
            .Select(feat => feat.ID)
            .ToList();
    }

    [Test]
    public async Task EveryArchetypeFeatBelongsToAnArchetypeWithADedication()
    {
        await Server.WaitAssertion(() =>
        {
            var seen = 0;
            foreach (var feat in Server.ProtoMan.EnumeratePrototypes<CFFeatPrototype>())
            {
                if (feat.Archetype is not { } id)
                    continue;

                seen++;
                Assert.That(Server.ProtoMan.TryIndex(id, out CFArchetypePrototype archetype), $"{feat.ID}: no archetype {id}");
                Assert.That(Server.ProtoMan.TryIndex(archetype.Dedication, out CFFeatPrototype dedication), $"{id}: no dedication");
                Assert.That(dedication.Traits, Does.Contain(CFArchetypes.DedicationTrait), dedication.ID);
                Assert.That(dedication.Archetype, Is.EqualTo(feat.Archetype), dedication.ID);
                Assert.That(dedication.Level, Is.EqualTo(2), dedication.ID);
                if (feat.ID != dedication.ID)
                {
                    Assert.That(feat.Traits, Does.Not.Contain(CFArchetypes.DedicationTrait), feat.ID);
                    Assert.That(feat.RequiresFeats, Does.Contain(new Robust.Shared.Prototypes.ProtoId<CFFeatPrototype>(dedication.ID)), feat.ID);
                }
            }

            Assert.That(seen, Is.GreaterThanOrEqualTo(15));
        });
    }

    [Test]
    public async Task TheSlotOffersDedicationsFirstAndThenThatArchetypesFeats()
    {
        await Server.WaitAssertion(() =>
        {
            var build = Scholar("Wizard");
            Assert.That(CFLevelUp.SlotsAt(Server.ProtoMan, build, 2), Does.Contain(CFLevelSlot.ArchetypeFeat));
            Assert.That(CFLevelUp.SlotsAt(Server.ProtoMan, build, 3), Does.Not.Contain(CFLevelSlot.ArchetypeFeat));
            Assert.That(CFLevelUp.SlotsAt(Server.ProtoMan, build, 4), Does.Contain(CFLevelSlot.ArchetypeFeat));

            var first = Offered(build, 2);
            Assert.That(first, Does.Contain("CFSorcererDedication"));
            Assert.That(first, Does.Contain("CFWitchDedication"));
            Assert.That(first, Does.Not.Contain("CFWizardDedication"), "A Wizard cannot multiclass into Wizard");
            Assert.That(first, Does.Not.Contain("CFFighterDedication"), "Strength and Dexterity are too low");
            Assert.That(first, Does.Not.Contain("CFBasicWitchcraft"), "It needs the dedication first");

            build.ArchetypeFeatLevel2 = "CFWitchDedication";
            build.Level = 4;
            var second = Offered(build, 4);
            Assert.That(second, Does.Contain("CFBasicWitchcraft"));
            Assert.That(second, Does.Contain("CFBasicWitchSpellcasting"));
            Assert.That(second, Does.Not.Contain("CFSorcererDedication"), "A second dedication waits for two more feats of the first");
            Assert.That(second, Does.Not.Contain("CFBasicBloodPotency"), "Another archetype's feat");
            Assert.That(second, Does.Not.Contain("CFWitchDedication"));

            // The level 4 feat goes when the dedication under it does.
            build.ArchetypeFeatLevel4 = "CFBasicWitchcraft";
            build.ArchetypeFeatLevel2 = null;
            CFSkills.DropUnqualifiedFeats(Server.ProtoMan, build, "Human");
            Assert.That(build.ArchetypeFeatLevel4, Is.Null);
        });
    }

    [Test]
    public async Task WithTheVariantOffThereIsNoSlot()
    {
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(CFCVars.FreeArchetype, false);
            try
            {
                Assert.That(CFLevelUp.SlotsAt(Server.ProtoMan, Scholar("Wizard"), 2), Does.Not.Contain(CFLevelSlot.ArchetypeFeat));
            }
            finally
            {
                Server.CfgMan.SetCVar(CFCVars.FreeArchetype, true);
            }
        });
    }

    /// <summary>
    /// The spell window a dedication's cantrips open on: the bloodline's tradition once one is picked, any of the bloodlines' before,
    /// and only cantrips of that tradition. The rank 1 spell of Basic Sorcerer Spellcasting reads the dedication's pick.
    /// </summary>
    [Test]
    public async Task ADedicationsSpellPicksFollowItsTradition()
    {
        await Server.WaitAssertion(() =>
        {
            var cantrips = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFSorcererDedication")).Choices[1];
            var spell = Server.ProtoMan.Index(new ProtoId<CFFeatPrototype>("CFBasicSorcererSpellcasting")).Choices[0];
            var build = Scholar("Bard");

            var open = CFOptionChoices.SpellTraditions(cantrips, build, "CFSorcererDedication");
            Assert.That(open, Has.Count.GreaterThan(1), "With no bloodline picked, any bloodline's tradition will do");

            Name(build, "CFSorcererDedication", "BloodlineDraconicArcane");
            Assert.That(CFOptionChoices.SpellTraditions(cantrips, build, "CFSorcererDedication"), Is.EqualTo(new[] { CFSpellTradition.Arcane }));
            Assert.That(CFOptionChoices.SpellTraditions(spell, build, "CFBasicSorcererSpellcasting"), Is.EqualTo(new[] { CFSpellTradition.Arcane }));

            var offered = CFOptionChoices.Allowed(Server.ProtoMan, cantrips, build, "Human", "CFSorcererDedication");
            Assert.That(offered, Is.Not.Empty);
            foreach (var id in offered)
            {
                var proto = Server.ProtoMan.Index<CFSpellPrototype>(id);
                Assert.That(proto.Rank, Is.Zero, $"{id} is not a cantrip");
                Assert.That(proto.HasTradition(CFSpellTradition.Arcane), $"{id} is not arcane");
            }
        });
    }

    /// <summary>A class with no spells of its own: the archetype's entry is the only one, so it is the main one.</summary>
    [Test]
    public async Task AFighterWithWizardDedicationPreparesArcaneSpellsOnIntelligence()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Scholar("Fighter"));
            Assert.That(SEntMan.HasComponent<CFSpellbookComponent>(hero), Is.False, "A Fighter does not cast");

            Level(hero, (build, ancestry) =>
            {
                build.ArchetypeFeatLevel2 = "CFWizardDedication";
                Name(build, "CFWizardDedication", "SchoolBattleMagic");
                Answer(build, ancestry, "CFWizardDedication", 1, 1, 2);
            });

            var book = SEntMan.GetComponent<CFSpellbookComponent>(hero);
            var entry = CFCastingEntries.Find(book, WizardEntry);
            Assert.That(entry, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(entry.Tradition, Is.EqualTo(CFSpellTradition.Arcane));
                Assert.That(entry.Ability, Is.EqualTo(CFAbility.Intelligence));
                Assert.That(entry.Prepared, Is.True);
                Assert.That(CFCastingEntries.Main(book), Is.SameAs(entry));
            });

            var cantrips = Spells(hero, WizardEntry);
            Assert.That(cantrips, Has.Count.EqualTo(2));
            Assert.That(SEntMan.System<CFSpellSystem>().HasSlot(hero, cantrips[0]), Is.True, "A cantrip is at will");
            Assert.That(CFDefense.SkillRank(Server.ProtoMan, SEntMan.GetComponent<CFCombatantComponent>(hero), "Arcana"),
                Is.GreaterThanOrEqualTo(CFProficiencyRank.Trained));

            // 10, Intelligence 2, and trained at level 2 is 4.
            Assert.That(Dc(hero, entry), Is.EqualTo(16));

            Level(hero);
            Level(hero, (build, ancestry) =>
            {
                build.ArchetypeFeatLevel4 = "CFBasicWizardSpellcasting";
                Answer(build, ancestry, "CFBasicWizardSpellcasting", 0, 0, 2);
            });

            Assert.Multiple(() =>
            {
                Assert.That(entry.Slots, Is.EqualTo(new[] { 0, 1 }));
                Assert.That(entry.Repertoire, Has.Count.EqualTo(2), "Two spells in the spellbook");
                Assert.That(entry.PreparedSlots, Has.Count.EqualTo(1), "One slot, so one of them is prepared");
                Assert.That(entry.PlannedSlots, Has.Count.EqualTo(1));
            });

            var spells = SEntMan.System<CFSpellSystem>();
            var prepared = Spells(hero, WizardEntry).First(spell => spell.Comp.Spell == entry.PreparedSlots[0].Spell);
            var other = Spells(hero, WizardEntry).First(spell => spell.Comp.Rank == 1 && spell.Comp.Spell != entry.PreparedSlots[0].Spell);
            Assert.That(spells.HasSlot(hero, prepared), Is.True);
            Assert.That(spells.HasSlot(hero, other), Is.False, "In the spellbook, but not prepared");
            Assert.That(spells.TrySpend(hero, prepared), Is.True);
            Assert.That(spells.HasSlot(hero, prepared), Is.False, "The one charge is spent");

            SEntMan.System<CFLongRestSystem>().LongRest(hero);
            Assert.That(spells.HasSlot(hero, prepared), Is.True, "A long rest prepares it again");
        });
    }

    /// <summary>A caster with a second way of casting: each spell pays from its own entry and uses its own attribute.</summary>
    [Test]
    public async Task AClericWithWitchDedicationKeepsItsTwoEntriesApart()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var start = Build("Cleric", CFAbility.Intelligence, CFAbility.Wisdom, CFAbility.Charisma, CFAbility.Constitution);
            start.Spells.Add(new CFSpellPick { Rank = 1, Index = 0, Spell = "Bless" });
            start.Spells.Add(new CFSpellPick { Rank = 1, Index = 1, Spell = "Bless" });
            var hero = Hero(start);

            Level(hero, (build, ancestry) =>
            {
                build.ArchetypeFeatLevel2 = "CFWitchDedication";
                Name(build, "CFWitchDedication", "PatronResentment");
                Answer(build, ancestry, "CFWitchDedication", 1, 1, 2);
            });

            var book = SEntMan.GetComponent<CFSpellbookComponent>(hero);
            var cleric = CFCastingEntries.Find(book, CFCastingEntries.ClassEntry("Cleric"));
            var witch = CFCastingEntries.Find(book, WitchEntry);
            Assert.That(cleric, Is.Not.Null);
            Assert.That(witch, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(CFCastingEntries.Main(book), Is.SameAs(cleric), "The class's entry stays the main one");
                Assert.That(cleric.Ability, Is.EqualTo(CFAbility.Wisdom));
                Assert.That(witch.Ability, Is.EqualTo(CFAbility.Intelligence));
                Assert.That(witch.Tradition, Is.EqualTo(CFSpellTradition.Occult), "The Resentment is an occult patron");
                Assert.That(witch.Prepared, Is.True);
                Assert.That(CFDefense.SkillRank(Server.ProtoMan, SEntMan.GetComponent<CFCombatantComponent>(hero), "Occultism"),
                    Is.GreaterThanOrEqualTo(CFProficiencyRank.Trained));
            });

            // Wisdom 3 from the class, an ancestry boost and a free boost. Intelligence 2.
            Assert.That(Dc(hero, cleric) - Dc(hero, witch), Is.EqualTo(1));

            var witchSpells = Spells(hero, WitchEntry);
            Assert.That(witchSpells, Has.Count.EqualTo(2));
            foreach (var cantrip in witchSpells)
            {
                Assert.That(Server.ProtoMan.Index(cantrip.Comp.Spell).HasTradition(CFSpellTradition.Occult), cantrip.Comp.Spell.Id);
            }

            var bless = Spells(hero, cleric.Id).First(spell => spell.Comp.Spell == "Bless");
            var spells = SEntMan.System<CFSpellSystem>();
            Assert.That(spells.TrySpend(hero, bless), Is.True);
            Assert.That(witch.Expended.Sum(), Is.Zero, "The Cleric's spell did not touch the witch's slots");

            // A long rest refreshes both, and the archetype's entry can go without the class's being touched.
            SEntMan.System<CFLongRestSystem>().LongRest(hero);
            Assert.That(CFPreparedSpells.Charges(cleric, "Bless").Ready, Is.EqualTo(2));

            Assert.That(SEntMan.System<CFSpellbookSystem>().RemoveEntry(hero, WitchEntry), Is.True);
            Assert.That(Spells(hero, WitchEntry), Is.Empty);
            Assert.That(CFCastingEntries.Find(book, WitchEntry), Is.Null);
            Assert.That(Spells(hero, cleric.Id).Any(spell => spell.Comp.Spell == "Bless"), Is.True);
        });
    }

    [Test]
    public async Task ASorcererDedicationCastsFromARepertoire()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            var hero = Hero(Scholar("Fighter"));
            Level(hero, (build, ancestry) =>
            {
                build.ArchetypeFeatLevel2 = "CFSorcererDedication";
                Name(build, "CFSorcererDedication", "BloodlineImperial");
                Answer(build, ancestry, "CFSorcererDedication", 1, 1, 2);
            });

            var book = SEntMan.GetComponent<CFSpellbookComponent>(hero);
            var entry = CFCastingEntries.Find(book, SorcererEntry);
            Assert.That(entry, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(entry.Prepared, Is.False);
                Assert.That(entry.Ability, Is.EqualTo(CFAbility.Charisma));
                Assert.That(entry.Tradition, Is.EqualTo(CFSpellTradition.Arcane), "The Imperial bloodline is arcane");
                Assert.That(Spells(hero, SorcererEntry), Has.Count.EqualTo(2));
            });

            Level(hero);
            Level(hero, (build, ancestry) =>
            {
                build.ArchetypeFeatLevel4 = "CFBasicSorcererSpellcasting";
                Answer(build, ancestry, "CFBasicSorcererSpellcasting", 0, 0);
            });

            Assert.That(entry.Slots, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(entry.KnownAtRank, Has.Count.EqualTo(1));

            var spells = SEntMan.System<CFSpellSystem>();
            var known = Spells(hero, SorcererEntry).First(spell => spell.Comp.Rank == 1);
            Assert.That(Server.ProtoMan.Index(known.Comp.Spell).HasTradition(CFSpellTradition.Arcane));
            Assert.That(spells.HasSlot(hero, known), Is.True);
            Assert.That(spells.TrySpend(hero, known), Is.True);
            Assert.That(spells.HasSlot(hero, known), Is.False, "Its one slot is spent");
        });
    }

    [Test]
    public async Task FighterFeatsGiveWhatTheySay()
    {
        _map = await CFDevMap.Load(Pair, Footprint);
        await Server.WaitAssertion(() =>
        {
            // A Witch, who has simple weapons only, with Strength 2 and Dexterity 2.
            var hero = Hero(Build("Witch", CFAbility.Strength, CFAbility.Dexterity, CFAbility.Constitution, CFAbility.Wisdom));
            var combat = SEntMan.GetComponent<CFCombatantComponent>(hero);
            Assert.That(CFDefense.AttackRank(Server.ProtoMan, combat, "MartialWeapons"), Is.EqualTo(CFProficiencyRank.Untrained));

            Level(hero, (build, ancestry) =>
            {
                Assert.That(Offered(build, 2), Does.Contain("CFFighterDedication"));
                build.ArchetypeFeatLevel2 = "CFFighterDedication";
                Answer(build, ancestry, "CFFighterDedication", 0, 0);
            });

            Assert.That(CFDefense.AttackRank(Server.ProtoMan, combat, "MartialWeapons"), Is.EqualTo(CFProficiencyRank.Trained));

            Level(hero);
            var before = combat.MaxHp;
            Level(hero, (build, _) => build.ArchetypeFeatLevel4 = "CFFighterResiliency");

            // The level itself gives the Witch 6 and Constitution, and the feat 6 on top.
            var constitution = SEntMan.GetComponent<CFAbilityScoreComponent>(hero).GetModifier(CFAbility.Constitution);
            Assert.That(combat.MaxHp - before, Is.EqualTo(6 + constitution + 6));
        });
    }
}
