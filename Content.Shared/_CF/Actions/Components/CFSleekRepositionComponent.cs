using Content.Shared.Actions;

namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFSleekRepositionComponent : Component;

[RegisterComponent]
public sealed partial class CFSleekDestinationComponent : Component;

public sealed partial class CFSleekDestinationEvent : WorldTargetActionEvent;
