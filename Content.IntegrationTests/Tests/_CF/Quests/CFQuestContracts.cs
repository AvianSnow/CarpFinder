using Content.Server.CF.Paper;
using Content.Server.CF.Quests;
using Content.Shared.CF.Quests;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.CF.Quests;

/// <summary>A finished quest is paid when its contract, signed by its company, is handed in at the board.</summary>
public static class CFQuestContracts
{
    /// <summary>Prints a contract for the entry, has <paramref name="user"/> sign it, and hands it in.</summary>
    public static bool SignAndHandIn(IEntityManager entMan, Entity<CFQuestBoardComponent> board, EntityUid user, CFQuestEntry entry)
    {
        var paper = Contract(entMan, board, entry, entMan.GetComponent<TransformComponent>(user).Coordinates);
        entMan.System<CFPaperCheckSystem>().Sign((paper, entMan.GetComponent<PaperComponent>(paper)), user, 0);
        return entMan.System<CFQuestBoardSystem>().TryHandIn(board, user, paper);
    }

    /// <summary>An unsigned contract for the entry, as the board prints one.</summary>
    public static EntityUid Contract(IEntityManager entMan, Entity<CFQuestBoardComponent> board, CFQuestEntry entry, EntityCoordinates at)
    {
        var paper = entMan.SpawnAttachedTo("CFPaper", at);
        entMan.System<PaperSystem>().SetContent(paper, "Signed: [signature]");
        var link = entMan.AddComponent<CFQuestPaperComponent>(paper);
        link.Board = board.Owner;
        link.Entry = entry.Id;
        return paper;
    }
}
