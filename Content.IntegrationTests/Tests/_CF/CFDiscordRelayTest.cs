using System.Collections.Generic;
using Content.Server.CF.DiscordRelay;

namespace Content.IntegrationTests.Tests.CF;

/// <summary>How game chat is written for Discord, as plain text. These need no game running.</summary>
[TestFixture]
[TestOf(typeof(CFDiscordRelayFormat))]
public sealed class CFDiscordRelayTest
{
    [Test]
    public void ALineIsTheNameInBracketsThenTheWords()
    {
        Assert.That(CFDiscordRelayFormat.Line("Kaw", "anyone got some gold?"), Is.EqualTo("[Kaw] anyone got some gold?"));
    }

    [Test]
    public void PingsLinksAndFormattingAreEscaped()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFDiscordRelayFormat.Escape("@everyone"), Is.EqualTo("\\@everyone"));
            Assert.That(CFDiscordRelayFormat.Escape("<@123>"), Is.EqualTo("\\<\\@123\\>"));
            Assert.That(CFDiscordRelayFormat.Escape("**loud**"), Is.EqualTo("\\*\\*loud\\*\\*"));
            Assert.That(CFDiscordRelayFormat.Escape("http://x.y"), Is.EqualTo("http:\\/\\/x.y"));
            Assert.That(CFDiscordRelayFormat.Escape("one\ntwo"), Is.EqualTo("one two"));
        });
    }

    [Test]
    public void LinesAreSentTogetherUpToDiscordsLimit()
    {
        var lines = new List<string> { new('a', 1200), new('b', 700), new('c', 300) };

        var first = CFDiscordRelayFormat.TakeMessage(lines);
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(new string('a', 1200) + "\n" + new string('b', 700)));
            Assert.That(lines, Has.Count.EqualTo(1));
        });

        Assert.That(CFDiscordRelayFormat.TakeMessage(lines), Is.EqualTo(new string('c', 300)));
        Assert.That(lines, Is.Empty);
    }

    [Test]
    public void ALineTooLongForOneMessageIsCut()
    {
        var lines = new List<string> { new('a', 3000) };

        Assert.That(CFDiscordRelayFormat.TakeMessage(lines), Has.Length.EqualTo(CFDiscordRelayFormat.MaxLength));
        Assert.That(lines, Is.Empty);
    }

    [Test]
    public void ABanLengthIsMinutesHoursOrDays()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("30", out var plain) && plain == 30);
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("45m", out var minutes) && minutes == 45);
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("2h", out var hours) && hours == 120);
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("7D", out var days) && days == 10080);
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("0", out var forever) && forever == 0);
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("griefing", out _), Is.False);
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("-5", out _), Is.False);
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("99999999d", out _), Is.False);
            Assert.That(CFDiscordAdminCommands.TryParseMinutes("", out _), Is.False);
        });
    }

    [Test]
    public void TheReasonIsEveryWordAfterTheNameAndTime()
    {
        var arguments = new List<string> { "Kaw", "2h", "killed", "the", "merchant" };

        Assert.Multiple(() =>
        {
            Assert.That(CFDiscordAdminCommands.Reason(arguments, 2), Is.EqualTo("killed the merchant"));
            Assert.That(CFDiscordAdminCommands.Reason(arguments, 5), Is.Null);
        });
    }
}
