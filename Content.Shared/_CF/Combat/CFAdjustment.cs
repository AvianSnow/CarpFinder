using Content.Shared.CF.Templates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Combat;

public enum CFAdjustmentKind : byte
{
    None,
    Elite,
    Weak,
}

/// <summary>
/// Monster Core's elite and weak adjustments, applied once when the creature appears. They are the Elite and Weak
/// monster templates (<see cref="CFMonsterTemplateSystem"/>), so a GM can take one off again or add others beside
/// it. Set it on a monster, or on a <c>CFEncounterSpawner</c> for everything it spawns.
/// </summary>
[RegisterComponent]
public sealed partial class CFAdjustmentComponent : Component
{
    [DataField(required: true)]
    public CFAdjustmentKind Kind;

    [DataField]
    public bool Applied;
}

public sealed partial class CFAdjustmentSystem : EntitySystem
{
    public static readonly ProtoId<CFMonsterTemplatePrototype> EliteTemplate = "Elite";
    public static readonly ProtoId<CFMonsterTemplatePrototype> WeakTemplate = "Weak";

    [Dependency] private CFMonsterTemplateSystem _templates = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFAdjustmentComponent> ent, ref MapInitEvent args)
    {
        Apply(ent);
    }

    /// <summary>Makes a creature elite or weak. A creature is only ever adjusted once.</summary>
    public void Adjust(EntityUid uid, CFAdjustmentKind kind)
    {
        if (kind == CFAdjustmentKind.None || HasComp<CFAdjustmentComponent>(uid))
            return;

        var comp = AddComp<CFAdjustmentComponent>(uid);
        comp.Kind = kind;
        Apply((uid, comp));
    }

    /// <summary>The template an adjustment is, or null for none.</summary>
    public static ProtoId<CFMonsterTemplatePrototype>? Template(CFAdjustmentKind kind)
    {
        return kind switch
        {
            CFAdjustmentKind.Elite => EliteTemplate,
            CFAdjustmentKind.Weak => WeakTemplate,
            _ => (ProtoId<CFMonsterTemplatePrototype>?) null,
        };
    }

    private void Apply(Entity<CFAdjustmentComponent> ent)
    {
        if (ent.Comp.Applied || Template(ent.Comp.Kind) is not { } template)
            return;

        ent.Comp.Applied = true;
        _templates.Add(ent, template);
    }

    /// <summary>The Hit Points an elite gains, or a weak creature loses, by the level it starts at.</summary>
    public static int HitPoints(int level, bool elite)
    {
        return CFTemplateRules.HitPoints(elite ? CFTemplateAdjustment.Elite : CFTemplateAdjustment.Weak, level);
    }
}
