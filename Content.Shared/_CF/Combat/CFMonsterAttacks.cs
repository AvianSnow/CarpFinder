using Content.Shared.CF.Actions;
using Content.Shared.CF.Afflictions;
using Content.Shared.CF.Checks;
using Content.Shared.CF.Effects;
using Content.Shared.CF.Traits;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Combat;

/// <summary>What a monster does, for an action, after a Strike that lists it lands (Monster Core's Grab, Knockdown, Push).</summary>
[Serializable, NetSerializable]
public enum CFFollowUp : byte
{
    None,

    /// <summary>Athletics against Fortitude: grabbed for 6 seconds, restrained on a critical success.</summary>
    Grab,

    /// <summary>A Trip.</summary>
    Knockdown,

    /// <summary>A Shove.</summary>
    Push,
}

/// <summary>One melee Strike of a monster: jaws, claw, tail.</summary>
[DataDefinition]
public sealed partial class CFMonsterAttack
{
    /// <summary>What the hand status and its action button call it: "jaws".</summary>
    [DataField(required: true)]
    public string Name = string.Empty;

    /// <summary>
    /// The action button a player in the body chooses this with, from <c>Actions/monster_buttons.yml</c>. Without one
    /// it goes by damage: jaws for piercing, a claw for slashing, else a fist.
    /// </summary>
    [DataField]
    public EntProtoId? Button;

    /// <summary>When set, only this shape can select or use the attack.</summary>
    [DataField]
    public CFWerewolfShape? Shape;

    /// <summary>The printed attack bonus, the +11 in "jaws +11".</summary>
    [DataField(required: true)]
    public int Attack;

    [DataField]
    public int Dice = 1;

    [DataField(required: true)]
    public int Die;

    /// <summary>The printed flat damage, the +4 in "2d8+4".</summary>
    [DataField]
    public int Bonus;

    [DataField] public bool LunarJaws;

    [DataField(required: true)]
    public string DamageType = string.Empty;

    /// <summary>Weapon traits by <c>cfTrait</c> id: Agile, Finesse, Reach10, Deadly and so on.</summary>
    [DataField]
    public List<ProtoId<CFTraitPrototype>> Traits = new();

    /// <summary>
    /// How far this attack reaches, in feet, for one longer than its traits say: a tail's 15. Zero uses the
    /// <c>Reach</c> trait's 10, or 5 without it.
    /// </summary>
    [DataField]
    public int ReachFeet;

    [DataField]
    public CFFollowUp FollowUp;

    /// <summary>The improved version: the follow-up costs no action.</summary>
    [DataField]
    public bool FollowUpFree;

    /// <summary>
    /// Only against a creature this one holds, as the owlbear's Gnaw on what its talons have. The AI takes it whenever
    /// it can and never otherwise.
    /// </summary>
    [DataField]
    public bool NeedsGrabbed;

    /// <summary>Zombie Bite requires a hold for the Strike itself. Gnaw still lands as a plain beak.</summary>
    [DataField]
    public bool RequiresHold;

    /// <summary>Run on a creature this attack damages: venom, extra acid, a condition.</summary>
    [DataField]
    public List<CFEffect> OnHit = new();
}

/// <summary>
/// A monster with more than one melee Strike, or with a Strike that grabs, knocks down or pushes. Each attack has its
/// own printed numbers, which replace <c>printedAttack</c> and <c>printedDamage</c>. With no player in the body,
/// <see cref="CFMonsterAttackSystem"/> picks the attack before each Strike. A creature with one plain attack can keep
/// the <c>natural*</c> fields on <c>CFCombatOptions</c> instead.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFMonsterAttacksComponent : Component
{
    [DataField(required: true)]
    public List<CFMonsterAttack> Attacks = new();

    /// <summary>The attack the next Strike is made with.</summary>
    [DataField, AutoNetworkedField]
    public int Current;

    /// <summary>Who the creature is fighting, as the AI last said. The pick keeps to attacks that reach it. Server-only.</summary>
    public EntityUid? Target;

    /// <summary>The body's own swing range, kept so an attack with reach can lengthen it and a short one put it back.</summary>
    public float BaseRange = -1f;
}

public sealed partial class CFMonsterAttackSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private CFActionPoolSystem _actions = default!;
    [Dependency] private CFEffectSystem _effects = default!;
    [Dependency] private CFManeuverSystem _maneuvers = default!;

    /// <summary>The attack the creature's next unarmed Strike uses, as weapon stats. False without the component.</summary>
    public bool TryStats(EntityUid user, string proficiency, out CFStrikeWeaponStats stats)
    {
        // A cursed humanoid keeps its original attack list intact for dawn.
        if (HasComp<CFMoonRampageComponent>(user))
        {
            stats = new CFStrikeWeaponStats(1, 8, "Piercing", proficiency, new CFWeaponTraits { Unarmed = true })
            {
                PrintedAttack = 11,
                PrintedDamage = 10,
            };
            return true;
        }

        stats = default;
        if (!TryCurrent(user, out var attack))
            return false;

        var traits = CFWeaponTraits.From(_prototypes, attack.Traits) with { Unarmed = true };
        stats = new CFStrikeWeaponStats(Math.Max(1, attack.Dice), attack.Die, attack.DamageType, proficiency, traits)
        {
            PrintedAttack = attack.Attack,
            NeedsGrabbed = attack.RequiresHold,
            PrintedDamage = attack.Bonus + (attack.LunarJaws && HasComp<CFMoonFrenzyComponent>(user) ? 2 : 0),
        };
        return true;
    }

    public bool TryCurrent(EntityUid user, out CFMonsterAttack attack)
    {
        attack = default!;
        if (!TryComp(user, out CFMonsterAttacksComponent? comp) || comp.Attacks.Count == 0)
            return false;

        attack = comp.Attacks[Math.Clamp(comp.Current, 0, comp.Attacks.Count - 1)];
        return Available(user, attack);
    }

    private bool Available(EntityUid uid, CFMonsterAttack attack)
    {
        return attack.Shape == null || CompOrNull<CFWerewolfComponent>(uid)?.Shape == attack.Shape;
    }

    /// <summary>How far an attack reaches, in feet: its own number, else its Reach trait's, else 5.</summary>
    public int ReachFeet(CFMonsterAttack attack)
    {
        if (attack.ReachFeet > 0)
            return attack.ReachFeet;

        var reach = CFWeaponTraits.From(_prototypes, attack.Traits).Reach;
        return Math.Max(CFFlanking.DefaultReachFeet, reach);
    }

    /// <summary>
    /// The attack with the best bonus once the multiple attack penalty is counted, the first listed on a tie. That is
    /// the main attack with no penalty, and an agile one after it. With a target, only attacks that reach it count,
    /// so a tail lashes out at what the jaws cannot get to. If nothing reaches, the pick is as if there were no target.
    /// </summary>
    public int Best(Entity<CFMonsterAttacksComponent> ent, EntityUid? target = null)
    {
        if (target is { } aimed && !TerminatingOrDeleted(aimed))
        {
            var sizes = EntityManager.System<CFSizeSystem>();

            // An attack only for what it holds, as Gnaw, comes first whenever it holds the target.
            if (Holds(ent, aimed))
            {
                for (var i = 0; i < ent.Comp.Attacks.Count; i++)
                {
                    var attack = ent.Comp.Attacks[i];
                    if (Available(ent, attack) && attack.NeedsGrabbed && sizes.InReach(ent, aimed, ReachFeet(attack)))
                        return i;
                }
            }

            var reaching = BestOf(ent, attack => !attack.NeedsGrabbed && sizes.InReach(ent, aimed, ReachFeet(attack)));
            if (reaching >= 0)
                return reaching;
        }

        return Math.Max(0, BestOf(ent, attack => !attack.NeedsGrabbed));
    }

    /// <summary>Whether this creature holds the target in a grab.</summary>
    private bool Holds(EntityUid ent, EntityUid target)
    {
        return TryComp(target, out CFConditionComponent? cond) && cond.Grabbed && cond.Grabber == ent;
    }

    private int BestOf(Entity<CFMonsterAttacksComponent> ent, Func<CFMonsterAttack, bool> fits)
    {
        var best = -1;
        var bestBonus = int.MinValue;
        for (var i = 0; i < ent.Comp.Attacks.Count; i++)
        {
            var attack = ent.Comp.Attacks[i];
            if (!Available(ent, attack) || !fits(attack))
                continue;

            var agile = attack.Traits.Contains("Agile");
            var bonus = attack.Attack + _actions.MapPenalty(ent, agile);
            if (bonus <= bestBonus)
                continue;

            best = i;
            bestBonus = bonus;
        }

        return best;
    }

    public void Select(Entity<CFMonsterAttacksComponent> ent, int index)
    {
        index = Math.Clamp(index, 0, Math.Max(0, ent.Comp.Attacks.Count - 1));
        if (ent.Comp.Attacks.Count == 0 || !Available(ent, ent.Comp.Attacks[index]))
            return;

        if (ent.Comp.Current != index)
        {
            ent.Comp.Current = index;
            Dirty(ent);
        }

        SetSwingRange(ent);
    }

    /// <summary>
    /// The body swings as far as the chosen attack reaches. Stock melee, which CF turns into Strikes, goes by the
    /// body's swing range, for a player's click and the AI alike.
    /// </summary>
    private void SetSwingRange(Entity<CFMonsterAttacksComponent> ent)
    {
        if (!_net.IsServer || !TryComp(ent, out MeleeWeaponComponent? melee) || ent.Comp.Attacks.Count == 0)
            return;

        if (ent.Comp.BaseRange < 0f)
            ent.Comp.BaseRange = melee.Range;

        var reach = ReachFeet(ent.Comp.Attacks[Math.Clamp(ent.Comp.Current, 0, ent.Comp.Attacks.Count - 1)]);
        var range = reach > CFFlanking.DefaultReachFeet
            ? Math.Max(ent.Comp.BaseRange, CFFlanking.Ss14SwingRange(reach))
            : ent.Comp.BaseRange;

        if (MathF.Abs(melee.Range - range) < 0.01f)
            return;

        melee.Range = range;
        Dirty(ent.Owner, melee);
    }

    /// <summary>The AI says who it is fighting, and the creature takes the best attack that reaches them.</summary>
    public void PickFor(Entity<CFMonsterAttacksComponent?> ent, EntityUid? target)
    {
        if (!_net.IsServer || !Resolve(ent, ref ent.Comp, false) || HasComp<ActorComponent>(ent))
            return;

        ent.Comp.Target = target;
        Select((ent.Owner, ent.Comp), Best((ent.Owner, ent.Comp), target));
    }

    /// <summary>With no player in the body, the creature takes its best attack for the next Strike.</summary>
    private void Repick(Entity<CFMonsterAttacksComponent> ent)
    {
        if (_net.IsServer && !HasComp<ActorComponent>(ent))
            Select(ent, Best(ent, ent.Comp.Target));
    }

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFMonsterAttacksComponent> ent, ref MapInitEvent args)
    {
        Repick(ent);
    }

    [SubscribeLocalEvent]
    private void OnTurn(Entity<CFMonsterAttacksComponent> ent, ref CFTurnRefilledEvent args)
    {
        Repick(ent);
    }

    /// <summary>
    /// A natural Strike is raised on the creature itself. On a hit it runs the attack's own effects and its Grab,
    /// Knockdown or Push, then picks the attack for the next Strike.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnStrike(Entity<CFMonsterAttacksComponent> ent, ref CFStrikeResolvedEvent args)
    {
        if (!_net.IsServer || args.User != ent.Owner || !args.Melee || HasComp<CFMoonRampageComponent>(ent))
            return;

        if (TryCurrent(ent, out var attack) && args.Degree.IsSuccess() && _mobState.IsAlive(args.Target))
        {
            // Check the hold again before applying a rider.
            if (args.Damage > 0 && attack.OnHit.Count > 0 && (!attack.NeedsGrabbed || Holds(ent, args.Target)))
            {
                _effects.Run(attack.OnHit, new CFEffectArgs
                {
                    User = ent,
                    Source = ent,
                    Target = args.Target,
                    Position = Transform(args.Target).Coordinates,
                    Defense = CFDefenseType.ArmorClass,
                    Degree = args.Degree,
                    Traits = new(attack.Traits),
                });
            }

            // A player can arm a monster's jaw or claw Grab even when its body has no hands.
            var armed = CompOrNull<CFBeastTechniqueComponent>(ent);
            if (armed is { GrabOnHit: true } && HasComp<ActorComponent>(ent)
                && (attack.FollowUp == CFFollowUp.Grab || armed.Technique == CFBeastTechnique.Worry))
            {
                armed.GrabOnHit = false;
                _maneuvers.FollowUp(ent, args.Target, CFFollowUp.Grab, attack.FollowUpFree);
            }
            else if (attack.FollowUp != CFFollowUp.None && !HasComp<ActorComponent>(ent))
            {
                // A dire wolf can seize prey for Worry or knock down a creature already in its jaws.
                var followUp = attack.FollowUp == CFFollowUp.Knockdown
                    && CompOrNull<CFBeastTechniqueComponent>(ent)?.Technique == CFBeastTechnique.Worry
                    && !Holds(ent, args.Target) ? CFFollowUp.Grab : attack.FollowUp;
                _maneuvers.FollowUp(ent, args.Target, followUp, attack.FollowUpFree);
            }

            if (HasComp<CFGhoulWhispersComponent>(ent) && !HasComp<ActorComponent>(ent))
                EntityManager.System<CFAfflictionSystem>().Whisper(ent, args.Target, spendAction: true);
        }

        Repick(ent);
    }

    /// <summary>A player in the body has a button for each attack, when there is more than one to choose from.</summary>
    [SubscribeLocalEvent]
    private void OnGetButtons(Entity<CFMonsterAttacksComponent> ent, ref CFGetMonsterButtonsEvent args)
    {
        if (ent.Comp.Attacks.Count < 2)
            return;

        for (var i = 0; i < ent.Comp.Attacks.Count; i++)
        {
            var attack = ent.Comp.Attacks[i];
            var damage = $"{Math.Max(1, attack.Dice)}d{attack.Die}" + (attack.Bonus > 0 ? $"+{attack.Bonus}" : string.Empty);
            args.Buttons.Add(new CFMonsterButtonOffer(
                attack.Button ?? DefaultButton(attack.DamageType),
                i,
                attack.Name.Substring(0, 1).ToUpperInvariant() + attack.Name.Substring(1),
                Loc.GetString(attack.NeedsGrabbed ? "cf-monster-button-attack-held" : "cf-monster-button-attack",
                    ("attack", attack.Attack),
                    ("damage", damage),
                    ("type", attack.DamageType.ToLowerInvariant()),
                    ("reach", ReachFeet(attack)),
                    ("agile", attack.Traits.Contains("Agile") ? "yes" : "no"))));
        }
    }

    private static EntProtoId DefaultButton(string damageType) => damageType switch
    {
        "Piercing" => "CFActMonsterJaws",
        "Slashing" => "CFActMonsterClaw",
        _ => "CFActMonsterFist",
    };

    [SubscribeLocalEvent]
    private void OnButtonState(Entity<CFMonsterAttacksComponent> ent, ref CFMonsterButtonStateEvent args)
    {
        if (args.Button != CFMonsterButton.Attack)
            return;

        args.Enabled = Usable(ent, args.Index);
        args.Toggled = args.Index == ent.Comp.Current;

        // Prey that got away takes its attack with it, or the next Strike would be made with a bite that cannot land.
        if (args.Toggled && !args.Enabled)
        {
            Select(ent, Best(ent));
            args.Toggled = args.Index == ent.Comp.Current;
        }
    }

    [SubscribeLocalEvent]
    private void OnButtonPressed(Entity<CFMonsterAttacksComponent> ent, ref CFMonsterButtonPressedEvent args)
    {
        if (args.Button != CFMonsterButton.Attack || !Usable(ent, args.Index))
            return;

        Select(ent, args.Index);
        _popup.PopupEntity(Loc.GetString("cf-monster-attack-now", ("attack", ent.Comp.Attacks[args.Index].Name)), ent, ent);
        args.Done = true;
    }

    /// <summary>Whether a player may choose this attack now: it is of the creature's shape, and it holds prey if it must.</summary>
    private bool Usable(Entity<CFMonsterAttacksComponent> ent, int index)
    {
        if (index < 0 || index >= ent.Comp.Attacks.Count || !Available(ent, ent.Comp.Attacks[index]))
            return false;

        return !ent.Comp.Attacks[index].NeedsGrabbed || HoldsAnything(ent);
    }

    private bool HoldsAnything(EntityUid ent)
    {
        var query = EntityQueryEnumerator<CFConditionComponent>();
        while (query.MoveNext(out _, out var held))
        {
            if (held.Grabbed && held.Grabber == ent)
                return true;
        }

        return false;
    }
}
