using Content.Shared.DoAfter;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.CF.Actions;

/// <summary>
/// What the right-click skill actions keep on a creature: when it may forage or look for tracks again, how long it
/// can see trails, and whether it is covering its own. The logic is server-side, in <c>CFSkillActionSystem</c>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFSkillActionsComponent : Component
{
    /// <summary>Covering its tracks: half Speed, and it leaves no scent trail. Networked, because movement is predicted.</summary>
    [DataField, AutoNetworkedField]
    public bool CoveringTracks;

    /// <summary>One round is one day. Only the server accounts for elapsed world seconds.</summary>
    [DataField, AutoNetworkedField] public bool Hustling;
    [DataField] public float HustledSeconds;

    /// <summary>Protects only against effects that require looking at their source.</summary>
    [DataField] public TimeSpan AvertedUntil;

    /// <summary>Magpie Snatch tracks distance walked, not just the distance from the starting tile.</summary>
    [DataField] public EntityUid? SnatchTarget;
    [DataField] public TimeSpan SnatchUntil;
    [DataField] public float SnatchFeet;

    /// <summary>A failed Squeeze leaves the character on the near side until they wriggle free.</summary>
    [DataField, AutoNetworkedField]
    public bool Wedged;

    [DataField] public EntityUid Crevice;
    [DataField] public TimeSpan NextWriggle;

    [DataField]
    public TimeSpan NextSubsist;

    /// <summary>A completed job, including a failed roll, uses this character's day of work.</summary>
    [DataField, AutoNetworkedField]
    public bool Worked;

    [DataField]
    public TimeSpan NextTrack;

    /// <summary>Where the character began to look for tracks, to tell whether it kept walking. Server only.</summary>
    [ViewVariables]
    public MapCoordinates TrackFrom;

    /// <summary>Until when a successful Track shows trails. Zero when it does not.</summary>
    [DataField]
    public TimeSpan TrackingUntil;

    /// <summary>Track gave the creature its trail sight, so it goes when the time runs out.</summary>
    [DataField]
    public bool BorrowedSmeller;
}

[Serializable, NetSerializable]
public sealed partial class CFRepairDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CFSubsistDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Teaching an animal one order (Train Animal).</summary>
[Serializable, NetSerializable]
public sealed partial class CFTrainAnimalDoAfterEvent : SimpleDoAfterEvent
{
    /// <summary>The order, a <c>CFAnimalOrder</c>.</summary>
    [DataField]
    public byte Order;
}

[Serializable, NetSerializable]
public sealed partial class CFTrackDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CFTreatDiseaseDoAfterEvent : SimpleDoAfterEvent;

/// <summary>The part of the skill actions both sides run: covering tracks halves Speed.</summary>
public sealed partial class CFSharedSkillActionSystem : EntitySystem
{
    public const float CoverTracksSpeed = 0.5f;

    [SubscribeLocalEvent]
    private void OnRefreshSpeed(Entity<CFSkillActionsComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Wedged)
            args.ModifySpeed(0f);
        else if (ent.Comp.CoveringTracks)
            args.ModifySpeed(CoverTracksSpeed);
        else if (ent.Comp.Hustling)
            args.ModifySpeed(2f);
    }
}
