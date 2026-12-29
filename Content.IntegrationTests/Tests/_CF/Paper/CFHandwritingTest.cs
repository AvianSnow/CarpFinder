using System.Collections.Generic;
using System.Linq;
using System.Text;
using Content.Client.CF.Paper;
using Content.Client.Paper.UI;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CF.Paper;
using Content.Shared.CF.Quests;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Content.Shared.Paper;
using static Content.Shared.Paper.PaperComponent;

namespace Content.IntegrationTests.Tests.CF.Paper;

/// <summary>Handwritten papers: the page a paper names, the hands it is written in, and every quest's papers.</summary>
[TestFixture]
[TestOf(typeof(CFHandTag))]
public sealed class CFHandwritingTest : GameTest
{
    /// <summary>What a handwritten paper may hold. Bold, italic and headings would switch back to a printed font.</summary>
    private static readonly string[] Tags = { "page", "hand", "strike", "underline", "color", "picture", "ribbon" };

    private static PaperBoundUserInterfaceState Read(string text)
    {
        return new PaperBoundUserInterfaceState(text, new(), PaperAction.Read);
    }

    [Test]
    public async Task APageTagDressesThePaper()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new PaperWindow();
            var background = window.FindControl<PanelContainer>("PaperBackground");
            Assert.That(background.PanelOverride, Is.Null);
            window.Populate(Read("[page=\"Diary\" hand=\"Goblin\"/]\nhello"));
            Assert.That(background.PanelOverride, Is.InstanceOf<StyleBoxTexture>());

            var nodes = window.FindControl<RichTextLabel>("WrittenTextLabel").GetFormattedMessage()!.Nodes;
            Assert.That(nodes.Any(n => n.Name == "page"), Is.False);
            Assert.That(nodes[0].Name, Is.EqualTo("hand"));
            Assert.That(nodes[0].Value.StringValue, Is.EqualTo("Goblin"));
            Assert.That(nodes[1].Value.StringValue, Is.EqualTo("hello"), "The page's own line is not left blank.");
        });
    }

    [Test]
    [TestCase("plain text")]
    [TestCase("[page=\"NoSuchPage\"/]\nhello")]
    [TestCase("later [page=\"Diary\"/]")]
    public async Task OtherPapersStayAsTheyWere(string text)
    {
        await Client.WaitAssertion(() =>
        {
            var window = new PaperWindow();
            window.Populate(Read(text));
            Assert.That(window.FindControl<PanelContainer>("PaperBackground").PanelOverride, Is.Null);
        });
    }

    [Test]
    public async Task ALineAcrossTheWordsKeepsTheirWidth()
    {
        await Client.WaitAssertion(() =>
        {
            var font = Font(CProtoMan.Index(new ProtoId<CFPaperHandPrototype>("Quill")));
            var struck = new CFLinedFont(font, CFFontLine.Through);
            Assert.That(struck.GetCharMetrics(new Rune('m'), 1f), Is.EqualTo(font.GetCharMetrics(new Rune('m'), 1f)));
            Assert.That(struck.GetLineHeight(1f), Is.EqualTo(font.GetLineHeight(1f)));
        });
    }

    private Font Font(CFPaperHandPrototype hand)
    {
        return new VectorFont(Client.ResolveDependency<IResourceCache>().GetResource<FontResource>(hand.Font), hand.Size);
    }

    [Test]
    public async Task EveryQuestPaperIsHandwritten()
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var factory = Client.ResolveDependency<IComponentFactory>();
            var papers = 0;
            foreach (var quest in CProtoMan.EnumeratePrototypes<CFQuestPrototype>().Where(q => !q.ID.Contains("Test")))
            {
                foreach (var objective in quest.Objectives)
                {
                    if (!CProtoMan.Index(objective.Target).TryComp(out CFQuestPaperClueComponent _, factory))
                        continue;

                    foreach (var key in objective.Texts)
                    {
                        papers++;
                        Check(key, loc.GetString(key, ("where", "to the north-east, a good way off")));
                    }
                }
            }

            Assert.That(papers, Is.GreaterThanOrEqualTo(24));
        });
    }

    [Test]
    public async Task EveryFoundPaperIsHandwritten()
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var factory = Client.ResolveDependency<IComponentFactory>();
            var papers = 0;
            foreach (var proto in CProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.TryComp(out CFWrittenPaperComponent written, factory))
                    continue;

                papers++;
                Check(written!.Text, loc.GetString(written.Text));
            }

            Assert.That(papers, Is.GreaterThanOrEqualTo(6));
        });
    }

    /// <summary>The words are put on a found paper as it appears in the world.</summary>
    [Test]
    public async Task AFoundPaperHasItsWords()
    {
        await Server.WaitAssertion(() =>
        {
            var paper = SEntMan.Spawn("CFFoundPaperWard");
            Assert.That(SEntMan.GetComponent<PaperComponent>(paper).Content, Does.StartWith("[page=\"Rite\"/]"));
            SEntMan.DeleteEntity(paper);
        });
    }

    /// <summary>A sheet that is not there only shows as an error when somebody opens the paper.</summary>
    [Test]
    public async Task EverySheetAndFontIsThere()
    {
        await Client.WaitAssertion(() =>
        {
            var resources = Client.ResolveDependency<IResourceManager>();
            Assert.Multiple(() =>
            {
                foreach (var look in CProtoMan.EnumeratePrototypes<CFPaperLookPrototype>())
                {
                    Assert.That(resources.ContentFileExists(look.Background), $"{look.ID}: {look.Background}");
                    if (look.Header is { } header)
                        Assert.That(resources.ContentFileExists(header), $"{look.ID}: {header}");
                    if (look.Footer is { } footer)
                        Assert.That(resources.ContentFileExists(footer), $"{look.ID}: {footer}");
                    foreach (var mark in look.Marks)
                    {
                        Assert.That(resources.ContentFileExists(mark.Texture), $"{look.ID}: {mark.Texture}");
                    }
                }

                foreach (var picture in CProtoMan.EnumeratePrototypes<CFPaperPicturePrototype>())
                {
                    Assert.That(resources.ContentFileExists(picture.Texture), $"{picture.ID}: {picture.Texture}");
                }

                foreach (var hand in CProtoMan.EnumeratePrototypes<CFPaperHandPrototype>())
                {
                    Assert.That(resources.ContentFileExists(hand.Font), $"{hand.ID}: {hand.Font}");
                }

                var contract = CProtoMan.Index(new EntProtoId("CFQuestContract"));
                Assert.That(contract.TryComp(out PaperVisualsComponent visuals, Client.ResolveDependency<IComponentFactory>()));
                Assert.That(resources.ContentFileExists(new ResPath(visuals!.BackgroundImagePath!)));
            });
        });
    }

    private void Check(string key, string text)
    {
        Assert.That(FormattedMessage.TryParse(text, out var nodes, out var error), Is.True, $"{key}: {error}");
        Assert.That(nodes![0].Name, Is.EqualTo("page"), key);
        var look = CProtoMan.Index<CFPaperLookPrototype>(nodes[0].Value.StringValue!);
        var hands = new Stack<Font>();
        hands.Push(Font(CProtoMan.Index<CFPaperHandPrototype>(
            nodes[0].Attributes.TryGetValue("hand", out var named) ? named.StringValue! : look.Hand.Id)));
        foreach (var node in nodes)
        {
            if (node.Name != null)
            {
                Assert.That(Tags, Does.Contain(node.Name), $"{key}: [{node.Name}] is not handwriting.");
                if (node is { Name: "picture", Closing: false })
                    Assert.That(CProtoMan.HasIndex<CFPaperPicturePrototype>(node.Value.StringValue!), $"{key}: {node.Value.StringValue}");

                if (node.Name != "hand")
                    continue;

                if (node.Closing)
                    hands.Pop();
                else
                    hands.Push(node.Value.StringValue is { } id ? Font(CProtoMan.Index<CFPaperHandPrototype>(id)) : hands.Peek());

                continue;
            }

            foreach (var rune in node.Value.StringValue!.EnumerateRunes())
            {
                if (!Rune.IsWhiteSpace(rune))
                    Assert.That(hands.Peek().GetCharMetrics(rune, 1f, false), Is.Not.Null, $"{key}: this hand has no '{rune}'.");
            }
        }

        Assert.That(hands, Has.Count.EqualTo(1), $"{key}: a [hand] is left open.");
    }
}
