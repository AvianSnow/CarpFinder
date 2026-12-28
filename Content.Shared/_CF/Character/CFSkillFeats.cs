using Content.Shared.Alert;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Crafting;
using Content.Shared.CF.Terrain;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

/// <summary>What the picks of Assurance, Specialty Crafting and Terrain Expertise are, on a character who has them. Server only.</summary>
[RegisterComponent]
public sealed partial class CFSkillFeatsComponent : Component
{
    /// <summary>The skill picked for Assurance, or null without the feat.</summary>
    [DataField]
    public string? AssuredSkill;

    /// <summary>Checks with the assured skill are not rolled. The player's own choice, from the alerts panel.</summary>
    [DataField]
    public bool Assured;

    /// <summary>The kind of goods picked for Specialty Crafting, or null without the feat.</summary>
    [DataField]
    public CFCraftSpecialty? Specialty;

    /// <summary>The terrain picked for Terrain Expertise, or null without the feat.</summary>
    [DataField]
    public CFFavoredTerrain? Terrain;
}

/// <summary>Skill feats that keep a pick: Assurance's switch on the alerts panel and the crafting specialty.</summary>
public sealed partial class CFSkillFeatSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private CFConditionSystem _conditions = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public static readonly ProtoId<AlertCategoryPrototype> Category = "CFAssurance";
    public static readonly ProtoId<AlertPrototype> OnAlert = "CFAssuranceOn";
    public static readonly ProtoId<AlertPrototype> OffAlert = "CFAssuranceOff";

    public void SetAssuredSkill(EntityUid mob, string? skill)
    {
        var feats = EnsureComp<CFSkillFeatsComponent>(mob);
        feats.AssuredSkill = skill;
        feats.Assured = false;
        Refresh((mob, feats));
    }

    /// <summary>Forgets every pick, for a build that is being put on the body again.</summary>
    public void Clear(EntityUid mob)
    {
        if (!TryComp(mob, out CFSkillFeatsComponent? feats))
            return;

        feats.Specialty = null;
        feats.Terrain = null;
        SetAssuredSkill(mob, null);
    }

    public void SetAssured(Entity<CFSkillFeatsComponent> ent, bool on)
    {
        ent.Comp.Assured = on && ent.Comp.AssuredSkill != null;
        Refresh(ent);
    }

    private void Refresh(Entity<CFSkillFeatsComponent> ent)
    {
        if (ent.Comp.AssuredSkill == null)
            _alerts.ClearAlertCategory(ent.Owner, Category);
        else
            _alerts.ShowAlert(ent.Owner, ent.Comp.Assured ? OnAlert : OffAlert);
    }

    [SubscribeLocalEvent]
    private void OnAlertClicked(Entity<CFSkillFeatsComponent> ent, ref CFAssuranceAlertEvent args)
    {
        if (args.Handled || !_net.IsServer || ent.Comp.AssuredSkill is not { } skill)
            return;

        args.Handled = true;
        SetAssured(ent, !ent.Comp.Assured);
        var name = Loc.GetString($"cf-pick-{skill.ToLowerInvariant()}");
        _popup.PopupEntity(ent.Comp.Assured
            ? Loc.GetString("cf-assurance-on", ("skill", name), ("result", _conditions.AssuredResult(ent, skill)))
            : Loc.GetString("cf-assurance-off", ("skill", name)), ent, ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFSkillFeatsComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _alerts.ClearAlertCategory(ent.Owner, Category);
    }
}

/// <summary>Clicking the Assurance button.</summary>
public sealed partial class CFAssuranceAlertEvent : BaseAlertEvent;
