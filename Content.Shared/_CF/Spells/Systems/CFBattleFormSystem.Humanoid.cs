using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Traits;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Spells;

/// <summary>A humanoid form has no battle form restrictions. The adventurer keeps their gear, spells and identity.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFHumanoidFormComponent : Component
{
    [DataField, AutoNetworkedField] public ProtoId<CFAncestryPrototype> Ancestry;
    [DataField, AutoNetworkedField] public bool Darkvision;
    [DataField, AutoNetworkedField] public bool LowLight;

    public TimeSpan Until;
    public CFSize OriginalSize;
    public float OriginalHeight;
    public float OriginalWidth;
    public bool AddedHumanoid;
    public bool AddedAncestry;
    public EntityUid? DismissAction;
}

public sealed partial class CFBattleFormSystem
{
    private static readonly ProtoId<CFTraitPrototype> HumanoidTrait = "Humanoid";

    private void ApplyHumanoid(EntityUid user, CFAncestryPrototype ancestry, int rank, float seconds)
    {
        if (!TryComp(user, out CFCombatantComponent? combat))
            return;

        var form = EnsureComp<CFHumanoidFormComponent>(user);
        form.Ancestry = ancestry.ID;
        form.Until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        form.Darkvision = rank >= 3 && ancestry.Darkvision;
        form.LowLight = rank >= 3 && ancestry.ID == "Elf";

        var traits = EnsureComp<CFTraitComponent>(user);
        form.AddedHumanoid = traits.Traits.Add(HumanoidTrait);
        form.AddedAncestry = traits.Traits.Add(ancestry.ID);
        Dirty(user, traits);

        var body = EnsureComp<CFBodySizeComponent>(user);
        form.OriginalSize = combat.Size;
        form.OriginalHeight = body.Height;
        form.OriginalWidth = body.Width;
        EntityManager.System<CFSizeSystem>().SetSize(user, combat, ancestry.Size, scaleSprite: true);
        EntityManager.System<CFCharacterFeatureSystem>().RefreshVision(user);
        form.DismissAction = _actions.AddAction(user, DismissAction);
        Dirty(user, form);
        _popup.PopupEntity(Loc.GetString("cf-battle-form-start", ("form", Loc.GetString(ancestry.Name))), user);
    }

    private void EndHumanoid(EntityUid user, CFHumanoidFormComponent form)
    {
        if (form.DismissAction is { } dismiss)
            _actions.RemoveAction(user, dismiss);

        if (TryComp(user, out CFTraitComponent? traits))
        {
            if (form.AddedAncestry)
                traits.Traits.Remove(form.Ancestry.Id);
            if (form.AddedHumanoid)
                traits.Traits.Remove(HumanoidTrait);
            Dirty(user, traits);
        }

        if (TryComp(user, out CFCombatantComponent? combat))
            EntityManager.System<CFSizeSystem>().SetSize(user, combat, form.OriginalSize);
        if (TryComp(user, out CFBodySizeComponent? body))
        {
            body.Height = form.OriginalHeight;
            body.Width = form.OriginalWidth;
            Dirty(user, body);
        }

        RemComp<CFHumanoidFormComponent>(user);
        EntityManager.System<CFCharacterFeatureSystem>().RefreshVision(user);
        _popup.PopupEntity(Loc.GetString("cf-battle-form-end"), user);
    }
}
