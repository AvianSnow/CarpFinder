namespace Content.Shared.CF.Classes;

[RegisterComponent]
public sealed partial class CFBestialSnarlingComponent : Component;

/// <summary>Remembers who heard this bard, even if they resisted the growl.</summary>
[RegisterComponent]
public sealed partial class CFSnarlingAudienceComponent : Component
{
    public readonly Dictionary<EntityUid, TimeSpan> ImmuneUntil = new();
}
