using Content.Server.Examine;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Recall;
using Content.Shared.Examine;

namespace Content.Server.CF.Recall;

/// <summary>
/// Recalls knowledge of whatever a player examines. It answers the request itself, so every binding of Examine and
/// every other way of examining does it.
/// </summary>
public sealed partial class CFRecallExamineSystem : EntitySystem
{
    [Dependency] private CFManeuverSystem _maneuvers = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    // After stock, whose reply builds the popup this one adds to.
    [SubscribeNetworkEvent(after: new[] { typeof(ExamineSystem) })]
    private void OnExamine(ExamineSystemMessages.RequestExamineInfoMessage request, EntitySessionEventArgs args)
    {
        var target = GetEntity(request.NetEntity);
        if (args.SenderSession.AttachedEntity is not { Valid: true } user || !Exists(target)
            || !_examine.CanExamine(user, target))
            return;

        if (_maneuvers.TryExamineRecall(user, target, out var remembered) is { } report)
            RaiseNetworkEvent(new CFRecallExamineEvent(request.NetEntity, request.Id, remembered, report), args.SenderSession);
    }
}
