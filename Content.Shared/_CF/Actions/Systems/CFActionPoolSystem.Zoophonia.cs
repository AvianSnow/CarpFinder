using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.CF.Spells;

namespace Content.Shared.CF.Actions;

public sealed partial class CFActionPoolSystem
{
    private bool IsAnimalCommand(EntityUid action)
    {
        return HasComp<CFCommandMountActionComponent>(action)
            || HasComp<CFCommandLeapActionComponent>(action)
            || HasComp<CFCommandStrikeActionComponent>(action);
    }

    private bool FreeCommandReady(EntityUid user)
    {
        return CompOrNull<CFCombatOptionsComponent>(user) is
            { ZoophonicComposition: true, FreeAnimalCommand: true, UsedZoophonicComposition: false };
    }

    private void SetCommandReady(EntityUid user, bool ready, bool spend = false)
    {
        if (!TryComp(user, out CFCombatOptionsComponent? options) || !options.ZoophonicComposition
            || options.UsedZoophonicComposition || options.FreeAnimalCommand == ready && !spend)
            return;

        options.FreeAnimalCommand = ready;
        options.UsedZoophonicComposition = spend;
        Dirty(user, options);
    }

    // Only the command costs the bard less. The animal still pays for a Leap, Strike or Seek.
    private void AfterZoophonicAction(EntityUid user, EntityUid action)
    {
        if (CompOrNull<CFCombatOptionsComponent>(user)?.ZoophonicComposition != true)
            return;

        var command = FreeCommandReady(user) && IsAnimalCommand(action);
        var composition = HasComp<CFCompositionComponent>(action)
            || CompOrNull<CFActivityComponent>(action)?.Kind == CFActivityKind.Anthem
            || TryComp(action, out CFSpellComponent? spell) && _prototypes.TryIndex(spell.Spell, out CFSpellPrototype? proto)
                && proto.Traits.Contains("Composition");
        SetCommandReady(user, composition, command);
    }

    public bool TrySpendCommand(EntityUid user)
    {
        if (!FreeCommandReady(user))
            return TrySpendActions(user, 1);

        SetCommandReady(user, false, spend: true);
        _stealth.Reveal(user);
        return true;
    }

    public void RestoreZoophonia(EntityUid user)
    {
        if (!TryComp(user, out CFCombatOptionsComponent? options)
            || !options.FreeAnimalCommand && !options.UsedZoophonicComposition)
            return;

        options.FreeAnimalCommand = false;
        options.UsedZoophonicComposition = false;
        Dirty(user, options);
    }
}
