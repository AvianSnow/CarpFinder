using Content.Shared.CF.Crafting;
using Content.Shared.CF.MonsterGear;
using Content.Shared.CF.Traits;
using Content.Shared.DoAfter;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Crafting;

/// <summary>
/// The Refine tab: working the monster parts on the bench into a weapon or armor beside them. The general workbench does
/// it, where runes are attached. No roll. What is on the bench is looked at again when the work is done.
/// </summary>
public sealed partial class CFWorkbenchSystem
{
    [Dependency] private CFMonsterGearSystem _gear = default!;

    private static readonly ProtoId<TagPrototype> GeneralBench = "CFRecipeWorkbench";
    private static readonly TimeSpan GearTime = TimeSpan.FromSeconds(4);

    /// <summary>What the Refine tab shows this user, or null at a bench that does not refine.</summary>
    public CFWorkbenchGearState? Gear(Entity<CFWorkbenchComponent> bench, EntityUid user)
    {
        if (!bench.Comp.RecipeTags.Contains(GeneralBench))
            return null;

        var placed = Placed(bench);
        var items = new List<CFWorkbenchGearEntry>();
        foreach (var item in placed)
        {
            if (_gear.KindOf(item) is not { } kind)
                continue;

            var gear = CompOrNull<CFMonsterGearComponent>(item);
            items.Add(new CFWorkbenchGearEntry(
                GetNetEntity(item),
                kind,
                _gear.WhyNot(item),
                gear?.Refined ?? 0,
                Math.Min(_gear.RoomToRefine(user, item), Credit(user, placed)),
                new List<CFImbuedPower>(gear?.Powers ?? new List<CFImbuedPower>()),
                Offers(user, item, kind, placed)));
        }

        return new CFWorkbenchGearState(items, _gear.LevelCap(user), _gear.IsTrained(user));
    }

    private int Credit(EntityUid user, HashSet<EntityUid> placed)
    {
        var total = 0;
        foreach (var part in placed)
        {
            total += _gear.Credit(user, part);
        }

        return total;
    }

    private List<CFGearOffer> Offers(EntityUid user, EntityUid item, CFGearKind kind, HashSet<EntityUid> placed)
    {
        var offers = new List<CFGearOffer>();
        foreach (var power in _prototypes.EnumeratePrototypes<CFImbuedPowerPrototype>())
        {
            if (power.Gear != kind)
                continue;

            if (power.Against.Count == 0)
            {
                Offer(null);
                continue;
            }

            foreach (var quarry in power.Against)
            {
                Offer(quarry);
            }

            void Offer(ProtoId<CFTraitPrototype>? against)
            {
                var credit = 0;
                foreach (var part in placed)
                {
                    if (_gear.Fits(part, power.ID, against))
                        credit += _gear.Credit(user, part);
                }

                var gain = credit == 0 ? 0 : Math.Min(credit, _gear.RoomToImbue(user, item, power.ID, against));
                if (gain > 0)
                    offers.Add(new CFGearOffer(power.ID, against, gain));
            }
        }

        return offers;
    }

    [SubscribeLocalEvent]
    private void OnGearMessage(Entity<CFWorkbenchComponent> ent, ref CFWorkbenchGearMessage args)
    {
        if (!ent.Comp.RecipeTags.Contains(GeneralBench)
            || !TryGetEntity(args.Item, out var item)
            || !Placed(ent).Contains(item.Value))
            return;

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(
            EntityManager,
            args.Actor,
            GearTime,
            new CFGearDoAfterEvent { Item = args.Item, Job = args.Job, Power = args.Power, Against = args.Against },
            ent,
            ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });

        if (started)
            _audio.PlayPvs(ent.Comp.CraftSound, ent);
    }

    [SubscribeLocalEvent]
    private void OnGearFinished(Entity<CFWorkbenchComponent> ent, ref CFGearDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryGetEntity(args.Item, out var item))
            return;

        args.Handled = true;
        var done = WorkGear(ent, args.User, item.Value, args.Job, args.Power, args.Against);
        _popup.PopupEntity(
            Loc.GetString(!done ? "cf-gear-nothing" : args.Job == CFGearJob.Salvage ? "cf-gear-salvaged" : "cf-gear-worked"),
            ent,
            args.User);
        SendState(ent, args.User);
    }

    /// <summary>Does one job with what lies on the bench now. False when there was nothing it could do.</summary>
    public bool WorkGear(
        Entity<CFWorkbenchComponent> bench,
        EntityUid user,
        EntityUid item,
        CFGearJob job,
        ProtoId<CFImbuedPowerPrototype>? power = null,
        ProtoId<CFTraitPrototype>? against = null)
    {
        var placed = Placed(bench);
        if (!bench.Comp.RecipeTags.Contains(GeneralBench) || !placed.Contains(item))
            return false;

        return job switch
        {
            CFGearJob.Refine => _gear.Refine(user, item, placed) > 0,
            CFGearJob.Imbue => power is { } chosen && _gear.Imbue(user, item, chosen, against, placed) > 0,
            CFGearJob.Salvage => _gear.Salvage(item).Count > 0,
            _ => false,
        };
    }
}
