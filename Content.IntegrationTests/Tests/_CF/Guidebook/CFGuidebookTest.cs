using System.Collections.Generic;
using System.Linq;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Components;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Guidebook;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests.CF.Guidebook;

/// <summary>
/// The guidebook's tree, its pages and the help buttons on items.
/// </summary>
[TestFixture]
public sealed class CFGuidebookTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: CFGuidebookTestDeletedHelp
  components:
  - type: GuideHelp
    guides: [ Power ]

- type: entity
  id: CFGuidebookTestMixedHelp
  components:
  - type: GuideHelp
    guides: [ Power, CFActions ]
";

    /// <summary>Stock items still name the stock guides that were deleted. Their help button must go.</summary>
    [Test]
    public async Task AHelpButtonWithOnlyDeletedGuidesOffersNothing()
    {
        await Client.WaitAssertion(() =>
        {
            var item = CEntMan.Spawn("CFGuidebookTestDeletedHelp", MapCoordinates.Nullspace);
            var guidebook = CEntMan.System<GuidebookSystem>();
            var help = CEntMan.GetComponent<GuideHelpComponent>(item);

            Assert.That(guidebook.CFExistingGuides(help), Is.Empty);

            var verbs = CEntMan.System<SharedVerbSystem>().GetLocalVerbs(item, item, typeof(ExamineVerb), force: true);
            Assert.That(verbs.Any(verb => verb.Text == Loc.GetString("guide-help-verb")), Is.False);
            CEntMan.DeleteEntity(item);
        });
    }

    [Test]
    public async Task AHelpButtonKeepsTheGuidesThatExist()
    {
        await Client.WaitAssertion(() =>
        {
            var item = CEntMan.Spawn("CFGuidebookTestMixedHelp", MapCoordinates.Nullspace);
            var help = CEntMan.GetComponent<GuideHelpComponent>(item);

            Assert.That(CEntMan.System<GuidebookSystem>().CFExistingGuides(help),
                Is.EqualTo(new[] { new ProtoId<GuideEntryPrototype>("CFActions") }));
            CEntMan.DeleteEntity(item);
        });
    }

    /// <summary>A machine's window has a "?" button that opens its guides: it must not open deleted ones.</summary>
    [Test]
    public async Task AWindowsHelpButtonOnlyOpensGuidesThatExist()
    {
        await Client.WaitAssertion(() =>
        {
            var deleted = CEntMan.Spawn("CFGuidebookTestDeletedHelp", MapCoordinates.Nullspace);
            var mixed = CEntMan.Spawn("CFGuidebookTestMixedHelp", MapCoordinates.Nullspace);

            var window = new FancyWindow();
            window.SetGuidebookFromEntity(CEntMan, deleted);
            Assert.That(window.HelpGuidebookIds, Is.Null, "a window whose guides are all deleted has no help button");

            window.SetGuidebookFromEntity(CEntMan, mixed);
            Assert.That(window.HelpGuidebookIds, Is.EqualTo(new[] { new ProtoId<GuideEntryPrototype>("CFActions") }));

            var opened = 0;
            var guidebook = CEntMan.System<GuidebookSystem>();
            guidebook.OnGuidebookOpen += (_, _, _, _, _) => opened++;
            Assert.DoesNotThrow(() => guidebook.OpenHelp(new List<ProtoId<GuideEntryPrototype>> { new("Power") }));
            Assert.That(opened, Is.Zero, "OpenHelp with only deleted guides opens nothing");

            CEntMan.DeleteEntity(deleted);
            CEntMan.DeleteEntity(mixed);
        });
    }

    /// <summary>A keybind tag naming no key function shows the bare name to the player.</summary>
    [Test]
    public async Task EveryKeyOnAPageExists()
    {
        var res = Client.ResolveDependency<IResourceManager>();
        var input = Client.ResolveDependency<Robust.Client.Input.IInputManager>();
        var key = new System.Text.RegularExpressions.Regex("keybind=\"([^\"]+)\"");

        await Client.WaitAssertion(() =>
        {
            foreach (var guide in CFGuides())
            {
                using var reader = res.ContentFileReadText(guide.Text);
                foreach (System.Text.RegularExpressions.Match match in key.Matches(reader.ReadToEnd()))
                {
                    var name = match.Groups[1].Value;
                    Assert.That(input.TryGetKeyBinding(new Robust.Shared.Input.BoundKeyFunction(name), out _),
                        $"{guide.ID} names the key \"{name}\", which is no key function");
                }
            }
        });
    }

    private const string CFPages = "/ServerInfo/Guidebook/_CF/";

    private static readonly string[] Roots =
    {
        "CFNewPlayer", "CFCharacterCreation", "CFPlaying", "CFMagic", "CFCrafting", "CFWorld", "CFCredits",
    };

    [Test]
    public async Task EveryChildExists()
    {
        await Client.WaitAssertion(() =>
        {
            foreach (var guide in CProtoMan.EnumeratePrototypes<GuideEntryPrototype>())
            {
                foreach (var child in guide.Children)
                    Assert.That(CProtoMan.HasIndex(child), $"{guide.ID} names a child {child} that does not exist");
            }
        });
    }

    [Test]
    public async Task EveryCFGuideHasAFileAndAName()
    {
        var res = Client.ResolveDependency<IResourceManager>();
        var loc = Client.ResolveDependency<ILocalizationManager>();
        await Client.WaitAssertion(() =>
        {
            foreach (var guide in CFGuides())
            {
                Assert.That(res.ContentFileExists(guide.Text), $"{guide.ID}: {guide.Text} does not exist");
                Assert.That(loc.HasString(guide.Name), $"{guide.ID}: no locale line for {guide.Name}");
            }
        });
    }

    [Test]
    public async Task EveryCFGuideHangsFromOneCFRoot()
    {
        await Client.WaitAssertion(() =>
        {
            var guides = CProtoMan.EnumeratePrototypes<GuideEntryPrototype>().ToList();
            var parents = new Dictionary<string, int>();
            foreach (var guide in guides)
            {
                foreach (var child in guide.Children)
                    parents[child.Id] = parents.GetValueOrDefault(child.Id) + 1;
            }

            var roots = guides.Where(g => !g.RuleEntry && !parents.ContainsKey(g.ID)).Select(g => g.ID).ToList();
            Assert.That(roots, Is.EquivalentTo(Roots));

            foreach (var guide in CFGuides())
            {
                if (Roots.Contains(guide.ID) || guide.RuleEntry)
                    continue;
                Assert.That(parents.GetValueOrDefault(guide.ID), Is.EqualTo(1), $"{guide.ID} must have one parent");
            }
        });
    }

    [Test]
    public async Task TheDefaultGuideIsTheNewPlayerPage()
    {
        var res = Client.ResolveDependency<IResourceManager>();
        await Client.WaitAssertion(() =>
        {
            foreach (var preset in new[] { "/ConfigPresets/Build/development.toml", "/ConfigPresets/server_config.toml" })
            {
                using var reader = res.ContentFileReadText(new ResPath(preset));
                Assert.That(reader.ReadToEnd(), Does.Contain("default_guide = \"CFNewPlayer\""), preset);
            }
        });
    }

    [Test]
    public async Task TheRulesHaveOurMrpSectionAndNoSiliconRules()
    {
        var res = Client.ResolveDependency<IResourceManager>();
        await Client.WaitAssertion(() =>
        {
            using (var reader = res.ContentFileReadText(new ResPath("/ServerInfo/Guidebook/ServerRules/DefaultRules.xml")))
            {
                var rules = reader.ReadToEnd();
                Assert.That(rules, Does.Contain("link=\"CFRuleM1\""));
                Assert.That(rules, Does.Not.Contain("link=\"RuleS"));
            }

            var m1 = CProtoMan.Index(new ProtoId<GuideEntryPrototype>("CFRuleM1"));
            Assert.That(m1.RuleEntry);
            using var page = res.ContentFileReadText(m1.Text);
            var text = page.ReadToEnd();
            foreach (var word in new[] { "Captain", "Head of Security", "alert", "station" })
                Assert.That(text, Does.Not.Contain(word).IgnoreCase, $"CFRuleM1 mentions {word}");
        });
    }

    /// <summary>
    /// Pages use the Remaster's terms and our own world. Golarion's places and gods are not ours to use, and legacy
    /// terms describe rules the game does not follow.
    /// </summary>
    [Test]
    public async Task NoPageUsesLegacyOrOffWorldTerms()
    {
        var res = Client.ResolveDependency<IResourceManager>();
        var banned = new[]
        {
            "Golarion", "Absalom", "Pharasma", "Iomedae", "Sarenrae", "Desna", "Varisia", "flat-footed", "Half-Orc",
            "Half-Elf", "ability score", "Nanotrasen", "space station",
        };

        await Client.WaitAssertion(() =>
        {
            foreach (var guide in CFGuides())
            {
                using var reader = res.ContentFileReadText(guide.Text);
                var text = reader.ReadToEnd();
                foreach (var word in banned)
                {
                    if (word == "space station" && guide.ID == "CFCredits")
                        continue;
                    // That page quotes each artist's own credit, which may name the game they made it for.
                    if (word is "space station" or "Nanotrasen" && guide.ID == "CFLicenseNonCommercial")
                        continue;
                    Assert.That(text, Does.Not.Contain(word).IgnoreCase, $"{guide.ID} uses \"{word}\"");
                }
            }
        });
    }

    [Test]
    public async Task EveryLinkLeadsToAPage()
    {
        var res = Client.ResolveDependency<IResourceManager>();
        var link = new System.Text.RegularExpressions.Regex("(?<!text)link=\"([^\"]+)\"");

        await Client.WaitAssertion(() =>
        {
            foreach (var guide in CFGuides())
            {
                using var reader = res.ContentFileReadText(guide.Text);
                foreach (System.Text.RegularExpressions.Match match in link.Matches(reader.ReadToEnd()))
                {
                    var target = match.Groups[1].Value;
                    Assert.That(CProtoMan.HasIndex<GuideEntryPrototype>(target), $"{guide.ID} links to \"{target}\", which is no page");
                }
            }
        });
    }

    /// <summary>Each licence the game uses has its own page under Credits and licences.</summary>
    [Test]
    public async Task EachLicenceHasItsOwnPage()
    {
        var res = Client.ResolveDependency<IResourceManager>();
        await Client.WaitAssertion(() =>
        {
            var credits = CProtoMan.Index(new ProtoId<GuideEntryPrototype>("CFCredits"));
            Assert.That(credits.Children.Select(c => c.Id), Is.SupersetOf(new[]
            {
                "CFLicenseOrc", "CFLicenseSrd", "CFOpenGameLicense", "CFLicenseMit", "CFLicenseNonCommercial",
            }));

            // Wizards of the Coast asks for this statement word for word, and no other credit to them.
            var srd = CProtoMan.Index(new ProtoId<GuideEntryPrototype>("CFLicenseSrd"));
            using var reader = res.ContentFileReadText(srd.Text);
            Assert.That(reader.ReadToEnd(), Does.Contain(
                "This work includes material from the System Reference Document 5.2 (“SRD 5.2”) by Wizards of the Coast LLC, "
                + "available at https://www.dndbeyond.com/srd. The SRD 5.2 is licensed under the Creative Commons Attribution 4.0 "
                + "International License, available at https://creativecommons.org/licenses/by/4.0/legalcode."));
        });
    }

    /// <summary>
    /// The non-commercial page lists every sprite and sound whose licence forbids commercial use. It is written by
    /// .agent/port-scripts/nc_assets.py: run that again when this fails.
    /// </summary>
    [Test]
    public async Task TheNonCommercialPageListsEveryNonCommercialAsset()
    {
        var res = Client.ResolveDependency<IResourceManager>();
        var metaLicence = new System.Text.RegularExpressions.Regex("\"license\"\\s*:\\s*\"(CC-BY-NC[^\"]*)\"");

        await Client.WaitAssertion(() =>
        {
            var expected = new List<string>();
            foreach (var root in new[] { "/Textures", "/Audio" })
            {
                foreach (var file in res.ContentFindFiles(new ResPath(root)))
                {
                    if (file.Filename == "meta.json")
                    {
                        using var meta = res.ContentFileReadText(file);
                        if (metaLicence.IsMatch(meta.ReadToEnd()))
                            expected.Add(file.Directory.ToString().TrimStart('/'));
                    }
                    else if (file.Filename == "attributions.yml")
                    {
                        using var attributions = res.ContentFileReadText(file);
                        var yaml = new YamlStream();
                        yaml.Load(attributions);
                        if (yaml.Documents.Count == 0 || yaml.Documents[0].RootNode is not YamlSequenceNode entries)
                            continue;

                        foreach (var node in entries.OfType<YamlMappingNode>())
                        {
                            if (!node.Children.TryGetValue("license", out var licence)
                                || !licence.ToString().StartsWith("CC-BY-NC")
                                || !node.Children.TryGetValue("files", out var files)
                                || files is not YamlSequenceNode names)
                            {
                                continue;
                            }

                            foreach (var name in names)
                                expected.Add($"{file.Directory.ToString().TrimStart('/')}/{name}");
                        }
                    }
                }
            }

            Assert.That(expected, Is.Not.Empty);
            var page = CProtoMan.Index(new ProtoId<GuideEntryPrototype>("CFLicenseNonCommercial"));
            using var reader = res.ContentFileReadText(page.Text);
            var text = reader.ReadToEnd();
            var missing = expected.Where(path => !text.Contains(path)).ToList();
            Assert.That(missing, Is.Empty, "Run .agent/port-scripts/nc_assets.py. Missing: " + string.Join(", ", missing.Take(10)));
        });
    }

    private IEnumerable<GuideEntryPrototype> CFGuides()
    {
        return CProtoMan.EnumeratePrototypes<GuideEntryPrototype>()
            .Where(g => g.Text.ToString().StartsWith(CFPages));
    }
}
