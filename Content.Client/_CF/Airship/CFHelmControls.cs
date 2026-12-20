using Content.Shared.CF.Airship;
using System.Linq;
using Content.Client.UserInterface.Controls;
using Content.Shared.CF.Adventure;
using Content.Shared.CF.ZLevels.Core.Components;
using Content.Shared.Shuttles.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client.CF.Airship;

/// <summary>
/// What CarpFinder adds to the helm's nav screen: two arrows that take the airship up or down a z-level, and three
/// buttons for how fast it flies. It sends its own messages on the console's interface, and reads the ship's state
/// from the ship each frame, so every helm aboard shows the same.
/// </summary>
public sealed partial class CFHelmControls : BoxContainer
{
    [Dependency] private IEntityManager _entities = default!;

    private EntityUid? _console;

    /// <summary>Whether the ship stood on the ground at the last refresh: the button then takes off.</summary>
    private bool _landed;

    public readonly Button UpButton;
    public readonly Button DownButton;
    public readonly Label LevelLabel;
    public readonly Button LandButton;
    public readonly Button DockingButton;
    public readonly Button CruiseButton;
    public readonly Button FullButton;

    public CFHelmControls()
    {
        IoCManager.InjectDependencies(this);

        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;

        AddChild(Header("cf-helm-level-header"));

        UpButton = new Button
        {
            Text = Loc.GetString("cf-helm-up"),
            ToolTip = Loc.GetString("cf-helm-up-tooltip"),
            MinWidth = 44,
        };
        DownButton = new Button
        {
            Text = Loc.GetString("cf-helm-down"),
            ToolTip = Loc.GetString("cf-helm-down-tooltip"),
            MinWidth = 44,
        };
        LevelLabel = new Label
        {
            HorizontalExpand = true,
            Align = Label.AlignMode.Center,
            ClipText = true,
        };

        UpButton.OnButtonDown += _ => Send(new CFAirshipVerticalInputMessage(1, true));
        UpButton.OnButtonUp += _ => Send(new CFAirshipVerticalInputMessage(1, false));
        DownButton.OnButtonDown += _ => Send(new CFAirshipVerticalInputMessage(-1, true));
        DownButton.OnButtonUp += _ => Send(new CFAirshipVerticalInputMessage(-1, false));

        var levels = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            Margin = new Thickness(3),
        };
        levels.AddChild(UpButton);
        levels.AddChild(LevelLabel);
        levels.AddChild(DownButton);
        AddChild(levels);

        // Land on the ground below, or take off from it: one button, whichever the ship can do.
        LandButton = new Button
        {
            Text = Loc.GetString("cf-helm-land"),
            ToolTip = Loc.GetString("cf-helm-land-tooltip"),
            HorizontalExpand = true,
            Margin = new Thickness(3, 0, 3, 3),
        };
        LandButton.OnPressed += _ => Send(new CFAirshipLandMessage(!_landed));
        AddChild(LandButton);

        AddChild(Header("cf-helm-speed-header"));

        DockingButton = SpeedButton(CFAirshipSpeedMode.Docking, "cf-helm-speed-docking");
        CruiseButton = SpeedButton(CFAirshipSpeedMode.Cruise, "cf-helm-speed-cruise");
        FullButton = SpeedButton(CFAirshipSpeedMode.Full, "cf-helm-speed-full");

        var speeds = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            Margin = new Thickness(3),
        };
        speeds.AddChild(DockingButton);
        speeds.AddChild(CruiseButton);
        speeds.AddChild(FullButton);
        AddChild(speeds);

        Refresh();
    }

    public void SetConsole(EntityUid? console)
    {
        _console = console;
        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh();
    }

    /// <summary>Reads the ship the console stands on and shows its level, its climb and its speed mode.</summary>
    public void Refresh()
    {
        EntityUid? ship = null;
        EntityUid? map = null;
        if (_entities.TryGetComponent(_console, out TransformComponent? xform))
        {
            ship = xform.GridUid;
            map = xform.MapUid;
        }

        var climbing = _entities.TryGetComponent(ship, out CFAirshipClimbComponent? climb);
        UpButton.Disabled = ship == null || climbing && !climb!.PilotControlled;
        DownButton.Disabled = ship == null || climbing && !climb!.PilotControlled;

        // A planet's ground is the map's own grid, and a ship there is set down on it (CFAirshipHelmSystem.IsLanded).
        _landed = map != null && _entities.HasComponent<MapGridComponent>(map);
        LandButton.Disabled = ship == null || climbing;
        LandButton.Text = Loc.GetString(_landed ? "cf-helm-take-off" : "cf-helm-land");
        LandButton.ToolTip = Loc.GetString(_landed ? "cf-helm-take-off-tooltip" : "cf-helm-land-tooltip");

        if (climbing)
        {
            LevelLabel.Text = Loc.GetString(climb!.Offset > 0 ? "cf-helm-rising" : "cf-helm-sinking");
        }
        else if (_entities.TryGetComponent(map, out CFZMapComponent? level) &&
                 _entities.TryGetComponent(level.NetworkUid, out CFZMapNetworkComponent? network) &&
                 network.ZLevels.Count > 0)
        {
            var lowest = network.ZLevels.Keys.Min();
            LevelLabel.Text = Loc.GetString("cf-helm-level",
                ("level", level.Depth - lowest + 1),
                ("levels", network.ZLevels.Keys.Max() - lowest + 1));
        }
        else
        {
            LevelLabel.Text = Loc.GetString("cf-helm-no-levels");
        }

        // A ship nobody has taken the helm of yet starts in Cruise.
        var mode = _entities.TryGetComponent(ship, out CFAirshipHelmComponent? helm)
            ? helm.Mode
            : CFAirshipSpeedMode.Cruise;

        DockingButton.Pressed = mode == CFAirshipSpeedMode.Docking;
        CruiseButton.Pressed = mode == CFAirshipSpeedMode.Cruise;
        FullButton.Pressed = mode == CFAirshipSpeedMode.Full;
        DockingButton.Disabled = ship == null;
        CruiseButton.Disabled = ship == null;
        FullButton.Disabled = ship == null;
    }

    private Button SpeedButton(CFAirshipSpeedMode mode, string text)
    {
        var button = new Button
        {
            Text = Loc.GetString(text),
            ToolTip = Loc.GetString(text + "-tooltip"),
            ToggleMode = true,
            HorizontalExpand = true,
        };
        button.OnPressed += _ => Send(new CFAirshipSpeedMessage(mode));
        return button;
    }

    private static StripeBack Header(string text)
    {
        var stripe = new StripeBack { MinSize = new(48, 48) };
        stripe.AddChild(new Label
        {
            Text = Loc.GetString(text),
            VerticalExpand = true,
            HorizontalAlignment = HAlignment.Center,
        });
        return stripe;
    }

    private void Send(BoundUserInterfaceMessage message)
    {
        if (_console is not { } console || !_entities.EntityExists(console))
            return;

        _entities.System<SharedUserInterfaceSystem>().ClientSendUiMessage(console, ShuttleConsoleUiKey.Key, message);

        // The server answers with the ship's state. Until then show what it has now, not what was clicked.
        Refresh();
    }
}
