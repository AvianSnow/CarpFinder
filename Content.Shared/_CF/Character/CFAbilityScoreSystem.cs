using Content.Shared.CF.Combat;
using Content.Shared.CF.Preferences;

namespace Content.Shared.CF.Character;

public sealed partial class CFAbilityScoreSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnCFWeaponExamine(Entity<CFAbilityScoreComponent> ent, ref GetCFDamageEvent args)
    {
        args.Modifier += ent.Comp.GetModifier(CFAbility.Strength);
    }
}
