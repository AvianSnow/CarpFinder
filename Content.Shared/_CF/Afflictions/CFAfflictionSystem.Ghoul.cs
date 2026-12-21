using Content.Shared.Bed.Sleep;
using Content.Shared.CF.Actions;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Factions;
using Content.Shared.CF.Languages;
using Content.Shared.Interaction;
using Content.Shared.Nutrition;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Afflictions;

[RegisterComponent]
public sealed partial class CFGhoulWhispersComponent : Component;

[RegisterComponent]
public sealed partial class CFGhoulWhisperActionComponent : Component;

[RegisterComponent]
public sealed partial class CFRecentRawMeatComponent : Component
{
    public TimeSpan Until;
}

public sealed partial class CFAfflictionSystem
{
    private static readonly ProtoId<CFAfflictionPrototype> ForbiddenCravings = "ForbiddenCravings";
    private static readonly ProtoId<TagPrototype> Meat = "Meat";
    private static readonly ProtoId<TagPrototype> Raw = "Raw";

    [SubscribeLocalEvent]
    private void OnWhisper(Entity<CFGhoulWhisperActionComponent> ent, ref CFActivityTargetEvent args)
    {
        if (_net.IsServer && !args.Handled)
            args.Handled = Whisper(args.Performer, args.Target, spendAction: false);
    }

    /// <summary>The wheel pays for player actions. An NPC pays when it follows its claw with a whisper.</summary>
    public bool Whisper(EntityUid ghoul, EntityUid target, bool spendAction)
    {
        if (!_net.IsServer || !HasComp<CFGhoulWhispersComponent>(ghoul) || !Exists(target)
            || !_mobState.IsAlive(ghoul) || _mobState.IsDead(target) || _conditions.Deafened(target)
            || !CanWhisperTo(target) || Stage(target, ForbiddenCravings) != null
            || !EntityManager.System<CFFactionSystem>().CanHarm(ghoul, target)
            || !EntityManager.System<CFSizeSystem>().InReach(ghoul, target)
            || !EntityManager.System<SharedInteractionSystem>().InRangeUnobstructed(ghoul, target, 1.5f))
            return false;

        var languages = EntityManager.System<CFLanguageSystem>();
        if (languages.TryGetSpoken(ghoul, out var language) && !languages.Understands(target, language.ID))
            return false;

        if (spendAction)
        {
            if (!EntityManager.System<CFActionPoolSystem>().TrySpendActions(ghoul, 1))
                return false;
            if (_conditions.Deafened(ghoul) && _conditions.FailsDisruptionCheck(ghoul))
                return false;
        }

        Expose(target, ForbiddenCravings);
        return true;
    }

    private bool CanWhisperTo(EntityUid target)
    {
        return _mobState.IsCritical(target) || HasComp<SleepingComponent>(target)
            || TryComp(target, out CFConditionComponent? cond)
                && (cond.Grabbed || cond.Values.ContainsKey(CFConditionKind.Restrained)
                    || cond.KnockedOutUntil > _timing.CurTime && _conditions.IsProne(target));
    }

    [SubscribeLocalEvent]
    private void OnEatMeat(Entity<CFCombatantComponent> ent, ref IngestingEvent args)
    {
        if (!_net.IsServer)
            return;

        var tags = EntityManager.System<TagSystem>();
        if (!tags.HasTag(args.Food, Meat) || !tags.HasTag(args.Food, Raw))
            return;

        EnsureComp<CFRecentRawMeatComponent>(ent).Until = _timing.CurTime + WorldTime(1440);
        if (TryComp(ent, out CFAfflictionsComponent? comp) && Find(comp, ForbiddenCravings) is { } curse)
        {
            curse.SickenedUntilCured = 0;
            RefreshMarkers(ent, comp);
        }
    }

    private bool EnterCravings(EntityUid uid, CFActiveAffliction active, ref int stage)
    {
        if (stage == 1)
            return true;

        var ate = CompOrNull<CFRecentRawMeatComponent>(uid)?.Until > _timing.CurTime;
        if (stage == 5)
        {
            if (ate)
            {
                EntityManager.System<CFDyingSystem>().Kill(uid);
                if (_mobState.IsDead(uid))
                    SpawnAttachedTo("CFMobGhoulStalker", Transform(uid).Coordinates);
                return false;
            }

            stage = 4;
        }

        var severe = stage == 4 && ate;
        var value = severe ? 2 : 1;
        if (active.SickenedUntilCured < value)
            active.SickenedUntilCured = Math.Max(active.SickenedUntilCured, _conditions.AfflictionSickness(uid, value));

        var damage = new CFDamageEffect { Dice = severe ? 4 : 2, Die = 6, DamageType = "Void", ScaleByDegree = false };
        damage.Apply(EntityManager, new CFEffectArgs { User = uid, Target = uid, Source = uid });
        return true;
    }
}
