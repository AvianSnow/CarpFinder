using Content.Server.CF.Character;
using Content.Shared.Body;
using Content.Shared.CF.Character;
using Content.Shared.CF.Combat;
using Content.Shared.CF.Party;
using Content.Shared.CF.Preferences;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Server.CF.Companions;

/// <summary>
/// Makes a <see cref="CFBuildCompanionComponent"/> body its build, as a player's character is made, and binds it to the
/// player beside it at its master's level.
/// </summary>
public sealed partial class CFBuildCompanionSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private HumanoidProfileSystem _humanoidProfile = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CFCharacterSpawnSystem _spawn = default!;
    [Dependency] private CFCompanionSystem _companions = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<CFBuildCompanionComponent> ent, ref MapInitEvent args)
    {
        if (!_prototypes.TryIndex(ent.Comp.Hero, out var hero))
            return;

        var profile = CFPremadeHeroes.CreateProfile(_prototypes, _markings, hero);
        _visualBody.ApplyProfileTo(ent.Owner, profile);
        _humanoidProfile.ApplyProfileTo(ent.Owner, profile);
        _metaData.SetEntityName(ent, profile.Name);
        _spawn.ApplyBuild(ent, profile);

        if (Nearest(ent) is not { } master)
            return;

        _companions.Bind(master, ent);
        if (TryComp(master, out CFCombatantComponent? combat))
            _companions.MatchOwnerLevel(master, combat);
    }

    /// <summary>The player character nearest it, within reach of a handshake.</summary>
    private EntityUid? Nearest(Entity<CFBuildCompanionComponent> ent)
    {
        var here = _transform.GetMapCoordinates(ent);
        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        foreach (var player in _lookup.GetEntitiesInRange<CFPlayerCharacterComponent>(here, ent.Comp.BindTiles))
        {
            var distance = (_transform.GetMapCoordinates(player).Position - here.Position).Length();
            if (distance < bestDistance)
            {
                best = player;
                bestDistance = distance;
            }
        }

        return best;
    }
}
