using Content.Server.CF.Companions;
using Content.Server.CF.Upkeep;
using Content.Shared.Actions;
using Content.Shared.CF.Character;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Companions;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Overlays;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Character;

/// <summary>
/// Sends a character back to level 1 on the body it has, as the Phylactery does. Everything its build and its
/// levels gave it is taken off, and the level 1 part of the build is run again as at spawn. What it carries stays.
/// </summary>
/// <remarks>
/// A grant can change almost anything, so nothing here tries to undo grants one by one. Every CarpFinder component
/// the body's prototype does not have is removed unless it is in <see cref="Kept"/>, the actions the build gave are
/// deleted, and <see cref="CFCharacterSpawnSystem.ApplyBuild"/> builds the character again. A new component that
/// must outlast this, because it is about the player or the world and not the build, goes in <see cref="Kept"/>.
/// </remarks>
public sealed partial class CFCharacterResetSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private CFCharacterSpawnSystem _spawn = default!;
    [Dependency] private CFCompanionSystem _companions = default!;
    [Dependency] private CFSummonedSystem _summoned = default!;
    [Dependency] private CFPlayerBodySystem _bodies = default!;
    [Dependency] private CFDyingSystem _dying = default!;

    /// <summary>
    /// Components that are about the player, the party or where the body is, not about the build. They stay as they are.
    /// </summary>
    private static readonly HashSet<string> Kept = new()
    {
        "CFBodySize",
        "CFCalledAirship",
        "CFChasmSlip",
        "CFRecallMemory",
        "CFCrew",
        "CFEncumbrance",
        "CFExperience",
        "CFFaction",
        "CFFlankSensor",
        "CFGOAPScentEmitter",
        "CFHarvestable",
        "CFHeroPoints",
        "CFJoinsParty",
        "CFKeepPlaying",
        "CFLadderClimber",
        "CFLanguages",
        "CFLastFloor",
        "CFLeaping",
        "CFLedgeGrace",
        "CFMagicKnowledge",
        "CFParty",
        "CFPartyInvites",
        "CFPlayerBody",
        "CFPlayerCharacter",
        "CFReactionOrder",
        "CFStaffBond",
        "CFRebuilding",
        "CFRestCooldown",
        "CFScent",
        "CFShopAccess",
        "CFStartingXp",
        "CFVoidFalling",
        "CFVoidSlip",
        "CFZActive",
        "CFZFlyer",
        "CFZLevelViewer",
        "CFZPhysics",
    };

    private const string SharedNamespace = "Content.Shared.CF";
    private const string ServerNamespace = "Content.Server.CF";

    private readonly List<IComponent> _toRemove = new();
    private readonly List<EntityUid> _toDismiss = new();

    /// <summary>
    /// Whether the character can be sent back to level 1: it has a build to start over from, and it is on its feet.
    /// </summary>
    public bool CanReset(EntityUid mob)
    {
        return TryComp(mob, out CFExperienceComponent? xp)
            && xp.Build != null
            && TryComp(mob, out CFCombatantComponent? combat)
            && combat.CurrentHp > 0
            && !_dying.IsDying(combat);
    }

    /// <summary>
    /// Level 1, 0 XP, and only what a new character of this build has: no later feats, spells, slots or class
    /// features, no conditions or spell effects, and nothing summoned. Hit Points are kept, up to the new maximum.
    /// Coins and gear are not touched: the caller takes what it wants.
    /// </summary>
    public bool ResetToLevelOne(EntityUid mob)
    {
        // Being on its feet is for the caller to ask first (CanReset). A character that dropped since is still reset:
        // by now it has been paid for.
        if (!TryComp(mob, out CFExperienceComponent? xp) || xp.Build == null || !TryComp(mob, out CFCombatantComponent? old))
            return false;

        var hitPoints = old.CurrentHp;
        var wounded = old.Wounded;
        var dyingValue = old.Dying;

        // The picks for later levels stay in the build, as a saved character's do: the Level Up tab starts from them.
        var build = xp.Build.Clone();
        build.Level = 1;

        var species = CompOrNull<HumanoidProfileComponent>(mob)?.Species ?? HumanoidCharacterProfile.DefaultSpecies;
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithCFBuild(build);

        DismissFollowers(mob, build);

        EnsureComp<CFRebuildingComponent>(mob);
        RemoveBuildActions(mob);
        RemoveBuildComponents(mob);
        ResetSpeed(mob);

        _spawn.ApplyBuild(mob, profile);
        RemComp<CFRebuildingComponent>(mob);

        // What it wears was given to the components that are gone.
        var reset = new CFCharacterResetEvent(mob);
        RaiseLocalEvent(ref reset);

        xp.Xp = 0;
        xp.DailyPlan.Clear();
        Dirty(mob, xp);

        var combat = Comp<CFCombatantComponent>(mob);
        combat.CurrentHp = hitPoints <= 0 ? 0 : Math.Min(hitPoints, Math.Max(1, combat.MaxHp));
        combat.Wounded = wounded;
        combat.Dying = dyingValue;
        Dirty(mob, combat);
        _dying.SyncHealthBar(mob, combat);

        ShrinkCompanions(mob, combat);
        return true;
    }

    /// <summary>
    /// Sends away what follows the character: summoned creatures, thralls and an eidolon go, and so does a pet the
    /// level 1 build would not have. A pet it would have stays, with its gear, and is brought down to level 1 after.
    /// </summary>
    private void DismissFollowers(EntityUid mob, CFCharacterBuildData build)
    {
        _toDismiss.Clear();

        var companions = EntityQueryEnumerator<CFCompanionComponent>();
        while (companions.MoveNext(out var uid, out var companion))
        {
            if (companion.Summoner != mob)
                continue;

            var keeps = !HasComp<CFSummonedComponent>(uid)
                && _prototypes.TryIndex<CFPetPrototype>(companion.PetId, out var pet)
                && CFPetMath.BuildGrants(_prototypes, build, pet.Kind, 1);

            if (!keeps)
                _toDismiss.Add(uid);
        }

        var thralls = EntityQueryEnumerator<CFThrallComponent>();
        while (thralls.MoveNext(out var uid, out var thrall))
        {
            if (thrall.Necromancer == mob && !_toDismiss.Contains(uid))
                _toDismiss.Add(uid);
        }

        if (TryComp(mob, out CFEidolonLinkComponent? link) && Exists(link.Eidolon) && !_toDismiss.Contains(link.Eidolon))
            _toDismiss.Add(link.Eidolon);

        foreach (var uid in _toDismiss)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (HasComp<CFSummonedComponent>(uid))
            {
                _summoned.Unsummon(uid);
                continue;
            }

            // A pet's collar and what is in its saddlebags are its master's, and are not lost with it.
            _bodies.DropBelongings(uid);
            QueueDel(uid);
        }
    }

    /// <summary>
    /// Deletes the actions the build gave: every CarpFinder action the body itself holds. Stock actions, and those an
    /// item in hand lends, are left. The build gives its level 1 actions again.
    /// </summary>
    private void RemoveBuildActions(EntityUid mob)
    {
        _toDismiss.Clear();
        foreach (var action in _actions.GetActions(mob))
        {
            if (action.Comp.Container != mob)
                continue;

            if (MetaData(action).EntityPrototype is { } prototype && prototype.ID.StartsWith("CF", StringComparison.Ordinal))
                _toDismiss.Add(action);
        }

        foreach (var action in _toDismiss)
        {
            _actions.RemoveAction(mob, action);
            QueueDel(action);
        }
    }

    private void RemoveBuildComponents(EntityUid mob)
    {
        var prototype = MetaData(mob).EntityPrototype;

        _toRemove.Clear();
        foreach (var component in AllComps(mob))
        {
            var type = component.GetType();
            var name = Factory.GetComponentName(type);
            if (prototype != null && prototype.Components.ContainsKey(name))
                continue;

            // Stock's night vision is how darkvision is drawn. The ancestry gives it again if it has it.
            if (component is NightVisionComponent)
            {
                _toRemove.Add(component);
                continue;
            }

            var space = type.Namespace ?? string.Empty;
            if (!space.StartsWith(SharedNamespace, StringComparison.Ordinal)
                && !space.StartsWith(ServerNamespace, StringComparison.Ordinal))
            {
                continue;
            }

            if (!Kept.Contains(name))
                _toRemove.Add(component);
        }

        foreach (var component in _toRemove)
        {
            if (!component.Deleted)
                RemComp(mob, component);
        }
    }

    /// <summary>A feat's Speed bonus is written into the body's base speed. The build works it out again from here.</summary>
    private void ResetSpeed(EntityUid mob)
    {
        if (!HasComp<MovementSpeedModifierComponent>(mob))
            return;

        // The usual humanoid speeds, unless the body's prototype has its own.
        var walk = 2.5f;
        var sprint = 4.5f;
        var acceleration = 20f;
        if (MetaData(mob).EntityPrototype is { } prototype
            && prototype.TryComp<MovementSpeedModifierComponent>(out var stock, Factory))
        {
            walk = stock.BaseWalkSpeed;
            sprint = stock.BaseSprintSpeed;
            acceleration = stock.BaseAcceleration;
        }

        _speed.ChangeBaseSpeed(mob, walk, sprint, acceleration);
    }

    /// <summary>The pets that stayed take their master's new level. One with more Hit Points than it now can have loses them.</summary>
    private void ShrinkCompanions(EntityUid mob, CFCombatantComponent combat)
    {
        _companions.MatchOwnerLevel(mob, combat);

        var query = EntityQueryEnumerator<CFCompanionComponent, CFCombatantComponent>();
        while (query.MoveNext(out var uid, out var companion, out var theirs))
        {
            if (companion.Summoner != mob || theirs.CurrentHp <= theirs.MaxHp)
                continue;

            theirs.CurrentHp = theirs.MaxHp;
            Dirty(uid, theirs);
        }
    }
}

/// <summary>Raised once a character was sent back to level 1 on the body it has: its bonuses are those of its build alone.</summary>
[ByRefEvent]
public readonly record struct CFCharacterResetEvent(EntityUid Mob);
