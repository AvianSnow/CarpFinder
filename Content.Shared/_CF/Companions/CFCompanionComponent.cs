using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Companions;

/// <summary>
/// A summoned ally: eidolon, animal companion, familiar, construct, thrall or other summon.
/// It thinks with a GOAP brain: it keeps its summoner's company, attacks enemies by itself, and goes for the creature
/// its summoner points at first.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFCompanionComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Summoner;

    /// <summary>
    /// The creature its summoner pointed at, which it goes for first while it can see it. Invalid when it chooses for
    /// itself.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid Target;

    /// <summary>An item the ally is bringing back. Invalid when it is not fetching.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid Fetch;

    /// <summary>True after the summoner points at themself, until it is sent somewhere else. It always keeps close.</summary>
    [DataField, AutoNetworkedField]
    public bool Following;

    /// <summary>
    /// It never fights: it picks no enemy and ignores an order to attack, as a familiar does. It still follows, comes when
    /// called and fetches.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Peaceful;

    /// <summary>
    /// A caster keeps its spell slots: it casts cantrips and focus spells, and a slot only when a friend is dying.
    /// Its master switches it from the companion's right-click menu.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool SaveSpells;

    /// <summary>How far it chases, set by its master (<c>CFCompanionSystem.SetStance</c>).</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<CFCompanionStancePrototype> Stance = "Defensive";

    /// <summary>The <c>cfPet</c> this ally was made from, which it levels by. Empty for a summon with no table.</summary>
    [DataField]
    public string PetId = string.Empty;

    /// <summary>The barding the ally was given, which counts toward its AC.</summary>
    [DataField]
    public string Barding = string.Empty;

    /// <summary>A loyal warhorse cannot be turned against its rider.</summary>
    [DataField, AutoNetworkedField]
    public bool Loyal;

    /// <summary>Nimble and savage animals gain their advanced maneuver and magical unarmed attacks.</summary>
    [DataField, AutoNetworkedField]
    public bool Advanced;

    /// <summary>Server-only. Its brain is switched off while it fetches, because the fetch walks it.</summary>
    [DataField]
    public bool BrainPaused;

    /// <summary>
    /// Server-only. Its summoner pointed at themself, and it is on its way back. Until it is beside them it fights
    /// nothing, because pointing is an order.
    /// </summary>
    [ViewVariables]
    public bool Recalled;

    /// <summary>Server-only. Frames spent in reach of a fetch item that would not be picked up.</summary>
    public int FetchWaits;
}
