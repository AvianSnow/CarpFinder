using Content.Shared.CF.Alchemy;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Cooking;

/// <summary>
/// Grinding at a mortar: use what it grinds on the mortar and wait. Wheat comes back as flour in the hand. A herb or a
/// monster's parts leave their essences in the bowl, to be poured out.
/// </summary>
public sealed partial class CFMortarSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private CFCookingSystem _cooking = default!;
    [Dependency] private CFRefiningSystem _refining = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    [SubscribeLocalEvent]
    private void OnInteractUsing(Entity<CFMortarComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryResult(ent, args.Used, out _) && _refining.Yields(args.Used, bottles: false) == null)
            return;

        args.Handled = true;
        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.GrindTime, new CFGrindDoAfterEvent(), ent, ent, args.Used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
        _audio.PlayPredicted(ent.Comp.Sound, ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnGrindDone(Entity<CFMortarComponent> ent, ref CFGrindDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        if (!TryResult(ent, used, out var result))
        {
            var name = Name(used);
            var ground = _solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var bowl, out _)
                         && _refining.TryRefine(used, bowl.Value, bottles: false);
            _popup.PopupEntity(Loc.GetString(ground ? "cf-refine-done" : "cf-refine-full", ("item", name)), ent, args.User);
            return;
        }

        _cooking.Replace(used, result);
        _popup.PopupEntity(Loc.GetString("cf-cooking-ground", ("item", used)), args.User, args.User);
    }

    /// <summary>What grinding this item in the mortar gives, if the mortar grinds it at all.</summary>
    public bool TryResult(Entity<CFMortarComponent> ent, EntityUid item, out EntProtoId result)
    {
        foreach (var (tag, gives) in ent.Comp.Grinds)
        {
            if (!_tags.HasTag(item, tag))
                continue;

            result = gives;
            return true;
        }

        result = default;
        return false;
    }
}
