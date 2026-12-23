using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Character;
using Content.Shared.CF.Languages;
using Content.Shared.CF.Shop;
using Content.Shared.Clothing;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.Player;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.CF.Character;

/// <summary>
/// Every premade hero is a finished character: the lobby's validation keeps every pick, nothing is left to choose, it can
/// join a round, and its gear fits the starting coin.
/// </summary>
[TestFixture]
[TestOf(typeof(CFPremadeHeroes))]
public sealed class CFPremadeHeroTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, InLobby = true };

    internal static readonly string[] Iconics =
    {
        "Corwin", "Solenne", "Aldous", "Sylvaine", "Ysolde", "Torvald", "Pitchwick",
        "Tobin", "Briala", "Morwenna",
        "Brenna", "Aveline", "Ellery", "Dariel", "Corvo", "Lisette",
        "Gorrick", "Hilde", "Wren", "Elarion",
        "Varga", "Haldor", "Orrin", "Pell",
        "Imra", "Anvil", "Caelan", "Ossath",
    };

    [Test]
    public async Task EveryIconicIsOfferedInOrder()
    {
        List<string> ids = default!;
        await Client.WaitPost(() => ids = CFPremadeHeroes.All(Client.ProtoMan).Select(hero => hero.ID).ToList());
        Assert.That(ids, Is.EqualTo(Iconics), "Every hero, in the order the list shows them.");
    }

    [Test]
    [TestCaseSource(nameof(Iconics))]
    public async Task AHeroIsAFinishedCharacter(string id)
    {
        // Checked on the client, where the lobby builds the hero, and reported on the test thread: an assert inside
        // WaitPost is lost when the pair is reused.
        var problems = new List<string>();
        void Check(bool ok, string what)
        {
            if (!ok)
                problems.Add(what);
        }

        await Client.WaitPost(() =>
        {
            var prototypes = Client.ProtoMan;
            var hero = prototypes.Index<CFPremadeHeroPrototype>(id);
            var profile = CFPremadeHeroes.CreateProfile(prototypes, Client.ResolveDependency<MarkingManager>(), hero);

            // What the server does with every profile it is sent.
            var saved = profile.Clone();
            saved.EnsureValid(Client.ResolveDependency<IPlayerManager>().LocalSession, IoCManager.Instance);

            var build = saved.CFBuild;
            var wanted = hero.Build;
            var ancestry = CFAttributeMath.FindAncestry(prototypes, saved.Species);
            var mods = CFAttributeMath.ComputeModifiers(prototypes, saved.Species, build);

            Check(saved.Species == hero.Species, $"species became {saved.Species}");
            foreach (var missing in CFCharacterRequirements.Missing(prototypes, saved))
                Check(false, $"cannot join: {missing}");

            Check(build.Equals(wanted), $"validation changed the build: {string.Join(", ", ChangedFields(wanted, build))}");
            Check(build.OptionPicks.Count == wanted.OptionPicks.Count,
                $"option picks dropped: {string.Join(", ", wanted.OptionPicks.Except(build.OptionPicks).Select(p => $"{p.Source}#{p.Slot}={p.Value}"))}");
            Check(build.ClassChoices.SequenceEqual(wanted.ClassChoices), "subclass picks dropped");
            Check(build.Languages.SequenceEqual(wanted.Languages), "languages dropped");
            Check(build.Deity == wanted.Deity, "deity dropped");

            var dropCheck = build.Clone();
            Check(!CFSkills.DropUnqualifiedFeats(prototypes, dropCheck, ancestry?.ID),
                $"a feat does not qualify: ancestry {dropCheck.AncestryFeat}, class {dropCheck.ClassFeat}, bonus {string.Join(",", dropCheck.BonusSkillFeats.Values)}");

            foreach (var slot in CFOptionChoices.Slots(prototypes, build, ancestry?.ID, 1))
            {
                Check(build.OptionPicks.Any(pick => pick.Source == slot.Source && pick.Slot == slot.Slot),
                    $"unanswered choice {slot.Source}#{slot.Slot} ({slot.Choice.Kind})");
            }

            var valid = CFOptionChoices.Valid(prototypes, build, ancestry?.ID);
            foreach (var pick in build.OptionPicks.Where(pick => !valid.Contains(pick)))
                Check(false, $"answer not allowed: {pick.Source}#{pick.Slot}={pick.Value}");

            Check(CFClassChoices.Selected(prototypes, build).Count == build.ClassChoices.Count, "a subclass pick is invalid");
            // Other tests add subclass options of their own, with Test in the id: those slots are not in the game.
            var classSlots = prototypes.EnumeratePrototypes<CFClassChoicePrototype>()
                .Where(choice => choice.Class == build.Class.Value && !choice.ID.Contains("Test"))
                .Select(choice => choice.Slot)
                .Distinct()
                .ToList();
            Check(classSlots.Count == build.ClassChoices.Count,
                $"subclass slots {string.Join(", ", classSlots)} for picks {string.Join(", ", build.ClassChoices)}");

            var cls = prototypes.Index(build.Class.Value);
            var training = CFSkills.ClassTraining(prototypes, build, ancestry?.ID, cls);
            var classSkills = training.Slots;
            Check(training.Picks.SequenceEqual(build.ClassTrainedSkills), "class skill picks overlap fixed training or exceed the available slots");
            Check(build.ClassTrainedSkills.Count == classSkills, $"{build.ClassTrainedSkills.Count} class skills for {classSkills} slots");
            Check(build.ClassTrainedSkills.Distinct().Count() == build.ClassTrainedSkills.Count, "a class skill is picked twice");

            var spellSlots = CFSpellSlots.ForClass(cls, build: build).Sum(rank => rank.Count);
            Check(CFSpellSlots.Allowed(prototypes, build).Count == build.Spells.Count, "a spell is of another tradition");
            Check(build.Spells.Count == spellSlots, $"{build.Spells.Count} spells for {spellSlots} slots");

            Check(build.FreeBoosts.Distinct().Count() == 4, "the free boosts are not four different attributes");
            var known = CFLanguageRules.Known(prototypes, ancestry, build.Languages, mods);
            Check(build.Languages.All(known.Contains), "a language it may not learn");
            Check(build.Languages.Count == CFLanguageRules.PickCount(mods),
                $"{build.Languages.Count} languages for {CFLanguageRules.PickCount(mods)} slots");

            var role = CFLoadouts.Role;
            var owned = saved.Loadouts.TryGetValue(role, out var loadout)
                ? loadout.SelectedLoadouts.Values.SelectMany(picks => picks).Select(pick => pick.Prototype.Id).ToList()
                : new List<string>();
            foreach (var gear in hero.Gear.Where(gear => !owned.Contains(gear.Id)))
                Check(false, $"gear not bought: {gear}");

            var left = CFCoins.Remaining(saved, prototypes);
            Check(left >= 0, $"the gear costs {-left} copper more than the starting coin");

            var markings = saved.Appearance.Markings.Values.SelectMany(layers => layers.Values).SelectMany(list => list).ToList();
            foreach (var marking in hero.Markings.Where(m => markings.All(kept => kept.MarkingId != m.Id)))
                Check(false, $"marking dropped: {marking.Id}");
        });

        Assert.That(problems, Is.Empty, $"{id} is not a finished character.");
    }

    /// <summary>The fields of a build that validation changed, with what each became.</summary>
    private static IEnumerable<string> ChangedFields(CFCharacterBuildData wanted, CFCharacterBuildData saved)
    {
        foreach (var field in typeof(CFCharacterBuildData).GetFields())
        {
            var before = Describe(field.GetValue(wanted));
            var after = Describe(field.GetValue(saved));
            if (before != after)
                yield return $"{field.Name} {before} -> {after}";
        }
    }

    private static string Describe(object value)
    {
        return value switch
        {
            null => "null",
            string text => text,
            CFOptionPick pick => $"{pick.Source}#{pick.Slot}={pick.Value}",
            CFSpellPick spell => $"{spell.Rank}/{spell.Index}={spell.Spell}",
            System.Collections.IDictionary map => "{" + string.Join(", ", map.Keys.Cast<object>().Select(key => $"{key}={map[key]}")) + "}",
            System.Collections.IEnumerable list => "[" + string.Join(", ", list.Cast<object>().Select(Describe)) + "]",
            _ => value.ToString(),
        };
    }
}
