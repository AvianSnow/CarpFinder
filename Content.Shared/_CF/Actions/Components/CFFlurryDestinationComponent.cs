using Content.Shared.Actions;

namespace Content.Shared.CF.Actions;

[RegisterComponent]
public sealed partial class CFFlurryDestinationComponent : Component;

public sealed partial class CFFlurryDestinationEvent : WorldTargetActionEvent;
