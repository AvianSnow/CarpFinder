namespace Content.Shared.CF.Items;

/// <summary>Raised on everything a creature carries, in bags too, as it finishes a long rest.</summary>
[ByRefEvent]
public readonly record struct CFItemRestedEvent(EntityUid Mob);
