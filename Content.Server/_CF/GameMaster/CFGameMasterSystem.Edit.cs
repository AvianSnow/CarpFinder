using Content.Server.Chat.Managers;
using Content.Server.CF.Character;
using Content.Server.CF.Phylactery;
using Content.Shared.CF.Character;
using Content.Shared.CF.GameMaster;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.GameMaster;

/// <summary>What became of an edit the GM applied.</summary>
public enum CFGmEditResult
{
    Applied,
    NotACharacter,
    CannotReset,
    Incomplete,
    BodySwapFailed,
}

public sealed partial class CFGameMasterSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFCharacterResetSystem _reset = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    /// <summary>
    /// Applies an edited build: the character goes back to level 1 on it and is given back every XP it had, to take
    /// its levels again. A new <paramref name="species"/> means a new body; <paramref name="body"/> is the body the
    /// character has after, which is the same one unless the ancestry changed.
    /// </summary>
    public CFGmEditResult TryApplyBuild(EntityUid mob, CFCharacterBuildData edited, string species, out EntityUid body)
    {
        body = mob;
        if (!IsCharacter(mob))
            return CFGmEditResult.NotACharacter;

        // Dead from stock damage (suffocation, cold) leaves Hit Points full: ask the body too.
        if (!_reset.CanReset(mob) || !_mobState.IsAlive(mob))
            return CFGmEditResult.CannotReset;

        var xp = Comp<CFExperienceComponent>(mob);
        var current = xp.Build!;
        var oldSpecies = CompOrNull<HumanoidProfileComponent>(mob)?.Species.Id ?? species;
        var oldAncestry = CFAttributeMath.FindAncestry(_prototypes, oldSpecies)?.ID ?? "";
        var newAncestry = CFAttributeMath.FindAncestry(_prototypes, species)?.ID ?? "";

        var prepared = CFGameMasterRules.PrepareEdit(_prototypes, current, CFGameMasterRules.Overlay(current, edited), oldAncestry, newAncestry);
        if (CFGameMasterRules.Missing(_prototypes, species, prepared, current).Count > 0)
            return CFGmEditResult.Incomplete;

        var total = _phylactery.TotalXp(mob);

        if (species != oldSpecies)
        {
            if (!TrySwapBody(mob, species, prepared, out body))
            {
                body = mob;
                return CFGmEditResult.BodySwapFailed;
            }

            xp = Comp<CFExperienceComponent>(body);
        }

        xp.Build = prepared;
        Dirty(body, xp);
        _reset.ResetToLevelOne(body);
        _experience.AddXp(body, total);

        var text = Loc.GetString("cf-gm-edited", ("levels", CFGameMasterRules.LevelsToRetake(total / CFExperienceComponent.XpPerLevel + 1)));
        _popup.PopupEntity(text, body, body, PopupType.Large);
        if (TryComp(body, out ActorComponent? actor))
            _chat.DispatchServerMessage(actor.PlayerSession, text);

        NoteChanged();
        return CFGmEditResult.Applied;
    }
}
