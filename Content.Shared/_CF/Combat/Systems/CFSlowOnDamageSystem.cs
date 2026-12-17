using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

namespace Content.Shared.CF.Combat;

/// <summary>
/// Turns off stock's slowdown from damage (<see cref="SlowOnDamageSystem"/>: 70% speed at 60 damage and 50% at 80 on
/// every species and simple mob). Pathfinder has no such rule: a creature moves at its full Speed until it drops, and
/// only conditions such as encumbered slow it. The stock damage bar mirrors missing Hit Points
/// (<see cref="CFDyingSystem.SyncHealthBar"/>), so a character at a fifth of its Hit Points moved at half speed.
/// </summary>
/// <remarks>
/// Stock asks the body how much of the slowdown applies before it uses it, which is how its own adrenaline effect
/// (<see cref="IgnoreSlowOnDamageComponent"/>) cancels it. Answering here leaves the stock system and every prototype
/// that has <see cref="SlowOnDamageComponent"/> as they are.
/// </remarks>
public sealed partial class CFSlowOnDamageSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnModifySpeed(Entity<SlowOnDamageComponent> ent, ref ModifySlowOnDamageSpeedEvent args)
    {
        args.Speed = 1f;
    }
}
