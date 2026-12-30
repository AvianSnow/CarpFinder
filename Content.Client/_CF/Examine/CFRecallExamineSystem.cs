using Content.Client.Examine;
using Content.Shared.CF.Recall;

namespace Content.Client.CF.Examine;

/// <summary>Puts what the server says a character recalls into the open examine popup.</summary>
public sealed partial class CFRecallExamineSystem : EntitySystem
{
    [Dependency] private ExamineSystem _examine = default!;

    [SubscribeNetworkEvent]
    private void OnRecall(CFRecallExamineEvent args)
    {
        _examine.CFAddRecall(GetEntity(args.Target), args.Id, args.Remembered, args.Report);
    }
}
