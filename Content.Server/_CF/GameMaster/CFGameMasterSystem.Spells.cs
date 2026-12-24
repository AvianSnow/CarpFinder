using Content.Shared.CF.Character;
using Content.Shared.CF.Spells;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GameMaster;

public sealed partial class CFGameMasterSystem
{
    [Dependency] private CFSpellbookSystem _spellbook = default!;
    [Dependency] private CFCharacterFeatureSystem _features = default!;

    /// <summary>
    /// Gives a character a spell for the round. A caster learns it into its main casting entry, to prepare or cast as
    /// any other; anyone else casts it at will. It is not part of the build, so an edit takes it away again.
    /// </summary>
    public bool GrantSpell(EntityUid mob, ProtoId<CFSpellPrototype> spell)
    {
        if (!IsCharacter(mob) || !_prototypes.TryIndex(spell, out var proto))
            return false;

        if (CFCastingEntries.Main(CompOrNull<CFSpellbookComponent>(mob)) is { } main)
        {
            if (main.Prepared || proto.Rank < 1)
                _spellbook.AddToRepertoire(mob, spell, main.Id);
            else
                _spellbook.Learn(mob, spell, main.Id, proto.Rank);
        }
        else if (!_features.GrantSpell(mob, spell))
        {
            return false;
        }

        NoteChanged();
        return true;
    }
}
