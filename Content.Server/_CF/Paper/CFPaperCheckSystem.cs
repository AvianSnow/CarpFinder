using Content.Shared.CF.Paper;
using Content.Shared.CF.Time;
using Content.Shared.GameTicking;
using Content.Shared.Paper;

namespace Content.Server.CF.Paper;

/// <summary>
/// What a reader does to a paper without a pen: ticks a box, writes into a blank, signs a signature line, or dates a
/// date line. Each changes only that one tag, so reading a paper is never a way to rewrite it. The idea is Starlight's
/// paperwork tags (<c>[check]</c>, <c>[form]</c>, <c>[signature]</c>, <c>[datetime]</c>); the paper window's own range
/// check decides who may.
/// </summary>
public sealed partial class CFPaperCheckSystem : EntitySystem
{
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private GameTicker _ticker = default!;

    /// <summary>The world clock's hour at round start: a round begins at dawn.</summary>
    private const double DawnHour = 6;

    [SubscribeLocalEvent]
    private void OnCheck(Entity<PaperComponent> ent, ref CFPaperCheckMessage args)
    {
        Set(ent, CFPaperChecks.Cycle(ent.Comp.Content, args.Index));
    }

    [SubscribeLocalEvent]
    private void OnForm(Entity<PaperComponent> ent, ref CFPaperFormMessage args)
    {
        if (CFPaperChecks.CleanForm(args.Text) is not { } written)
            return;

        Set(ent, CFPaperChecks.FillNth(ent.Comp.Content, CFPaperChecks.FormTag, args.Index, $"[italic]{written}[/italic]"));
    }

    [SubscribeLocalEvent]
    private void OnSign(Entity<PaperComponent> ent, ref CFPaperSignMessage args)
    {
        Sign(ent, args.Actor, args.Index);
    }

    /// <summary>Signs the signature line at <paramref name="index"/> with the signer's name, and notes who signed.</summary>
    public bool Sign(Entity<PaperComponent> ent, EntityUid signer, int index)
    {
        var name = Robust.Shared.Utility.FormattedMessage.EscapeText(Name(signer));
        if (!Set(ent, CFPaperChecks.FillNth(ent.Comp.Content, CFPaperChecks.SignatureTag, index,
                $"[bolditalic]{name}[/bolditalic]")))
        {
            return false;
        }

        EnsureComp<CFPaperSignaturesComponent>(ent).Signers.Add(signer);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnDate(Entity<PaperComponent> ent, ref CFPaperDateMessage args)
    {
        Set(ent, CFPaperChecks.FillNth(ent.Comp.Content, CFPaperChecks.DateTag, args.Index, Today()));
    }

    /// <summary>Today on the world clock, as a paper writes it: the day of the round and the hour.</summary>
    public string Today()
    {
        var rate = 4f;
        var clocks = EntityQueryEnumerator<CFTimeComponent>();
        if (clocks.MoveNext(out var clock))
            rate = clock.InGameSecondsPerRealSecond;

        var hours = DawnHour + _ticker.RoundDuration().TotalHours * rate;
        var day = (int) (hours / 24) + 1;
        var minutes = (int) (hours % 24 * 60);
        return Loc.GetString("cf-paper-datetime", ("day", day), ("time", $"{minutes / 60:D2}:{minutes % 60:D2}"));
    }

    private bool Set(Entity<PaperComponent> ent, string? text)
    {
        if (text == null || text.Length > ent.Comp.ContentSize)
            return false;

        _paper.SetContent(ent, text);
        return true;
    }
}
