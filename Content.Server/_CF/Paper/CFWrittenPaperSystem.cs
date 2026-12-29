using Content.Shared.CF.Paper;
using Content.Shared.Paper;
using static Content.Shared.Paper.PaperComponent;

namespace Content.Server.CF.Paper;

/// <summary>Writes the papers found lying in adventures (<see cref="CFWrittenPaperComponent"/>).</summary>
public sealed partial class CFWrittenPaperSystem : EntitySystem
{
    [Dependency] private PaperSystem _paper = default!;

    [SubscribeLocalEvent(after: [typeof(PaperSystem)])]
    private void OnMapInit(Entity<CFWrittenPaperComponent> ent, ref MapInitEvent args)
    {
        _paper.SetContent(ent.Owner, Loc.GetString(ent.Comp.Text));
    }

    /// <summary>Stock paper takes text a client sends even while the paper is only being read.</summary>
    [SubscribeLocalEvent(after: [typeof(PaperSystem)])]
    private void OnTyped(Entity<CFWrittenPaperComponent> ent, ref PaperInputTextMessage args)
    {
        _paper.SetContent(ent.Owner, Loc.GetString(ent.Comp.Text));
    }
}
