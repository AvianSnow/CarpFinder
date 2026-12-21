namespace Content.Shared.CF.Actions;

/// <summary>Marks the targeted Performance activity. The performer can focus on one or play to a crowd.</summary>
[RegisterComponent]
public sealed partial class CFFascinatingPerformanceComponent : Component;

/// <summary>Temporary immunity belongs to each observer and performer pair, including failed attempts.</summary>
[RegisterComponent]
public sealed partial class CFPerformanceAudienceComponent : Component
{
    public bool Group;
    public readonly Dictionary<EntityUid, TimeSpan> ImmuneUntil = new();
}
