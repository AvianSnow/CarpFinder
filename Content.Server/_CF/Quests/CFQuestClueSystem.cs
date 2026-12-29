using Content.Shared.CF.Quests;
using Content.Shared.Paper;
using static Content.Shared.Paper.PaperComponent;

namespace Content.Server.CF.Quests;

/// <summary>
/// Keeps a paper clue as it was written: stock paper takes text a client sends even while the paper is only being
/// read. Pens and stamps are stopped by the quest's own handler.
/// </summary>
public sealed partial class CFQuestClueSystem : EntitySystem
{
    [Dependency] private PaperSystem _paper = default!;

    [SubscribeLocalEvent(after: [typeof(PaperSystem)])]
    private void OnTyped(Entity<CFQuestPaperClueComponent> ent, ref PaperInputTextMessage args)
    {
        _paper.SetContent(ent.Owner, ent.Comp.Story);
    }
}
