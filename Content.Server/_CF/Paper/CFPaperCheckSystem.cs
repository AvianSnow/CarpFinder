using Content.Shared.CF.Paper;
using Content.Shared.Paper;

namespace Content.Server.CF.Paper;

/// <summary>
/// A reader clicked a box on a paper: it moves on one state. Only the box changes, so no pen is needed, and the
/// paper window's own range check decides who may.
/// </summary>
public sealed partial class CFPaperCheckSystem : EntitySystem
{
    [Dependency] private PaperSystem _paper = default!;

    [SubscribeLocalEvent]
    private void OnCheck(Entity<PaperComponent> ent, ref CFPaperCheckMessage args)
    {
        if (CFPaperChecks.Cycle(ent.Comp.Content, args.Index) is not { } text || text.Length > ent.Comp.ContentSize)
            return;

        _paper.SetContent(ent, text);
    }
}
