// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its pop out windows.
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.UserInterface.PopOut;

/// <summary>
/// What a window that can pop out to the desktop offers, whatever window class it is built on.
/// </summary>
public interface ICFPopOutWindow
{
    /// <summary>
    /// Raised when the window is closed for good, in game or as a desktop window.
    /// </summary>
    event Action? OnFinalClose;

    /// <summary>
    /// Whether the contents are in a desktop window now.
    /// </summary>
    bool IsPoppedOut { get; }

    /// <summary>
    /// Closes the desktop window if it is open.
    /// </summary>
    void DisposePopOut();

    // These already exist on BaseWindow; listed here so the helpers can open the window.
    void Open(Vector2 position);
    void OpenCentered();
}

/// <summary>
/// Shared code for moving a window's contents into a real desktop window.
/// </summary>
public static class CFPopOutHelper
{
    /// <summary>
    /// Style class of a small button in a window's header that is not the close button: pop out, maximize.
    /// </summary>
    public const string HeaderButtonStyleClass = "CFWindowHeaderButton";

    /// <summary>Style class of what is behind a popped out window: always solid.</summary>
    public const string BackgroundStyleClass = "CFPopOutBackground";

    public const string PopOutIcon = "/Textures/_Starlight/Interface/Nano/pop_out.svg.png";

    /// <summary>
    /// Moves <paramref name="content"/> into a desktop window and shows it. The same controls are moved over,
    /// so nothing loses its state.
    /// </summary>
    /// <param name="cancelClose">
    /// Asked when the player closes the desktop window; returning true keeps it open,
    /// such as while unsaved changes are being asked about.
    /// </param>
    public static OSWindow Show(string title, Vector2 size, Control content, Action onClosed, Func<bool>? cancelClose = null)
    {
        // The plain size, not pixels: the engine scales it.
        var window = new OSWindow
        {
            Title = title,
            SetSize = size,
        };

        window.Closed += onClosed;
        if (cancelClose != null)
        {
            window.Closing += args =>
            {
                if (cancelClose())
                    args.Cancel = true;
            };
        }

        var panel = new PanelContainer { StyleClasses = { BackgroundStyleClass } };
        panel.AddChild(content);

        window.AddChild(panel);
        window.Show();

        return window;
    }

    /// <summary>
    /// The pop out button, for a window header.
    /// </summary>
    public static TextureButton MakeButton()
    {
        return new TextureButton
        {
            StyleClasses = { HeaderButtonStyleClass },
            TexturePath = PopOutIcon,
            VerticalAlignment = Control.VAlignment.Center,
            ToolTip = Loc.GetString("cf-window-pop-out"),
            Margin = new Thickness(0, 0, 6, 0),
        };
    }

    /// <summary>
    /// Builds a pop outable window for a bound user interface, closes the interface when the window closes
    /// for good, and opens it where it was last, or centred the first time.
    /// </summary>
    public static T CreatePopOutableWindow<T>(this BoundUserInterface bui, IEntityManager entMan)
        where T : Control, ICFPopOutWindow, new()
    {
        var window = bui.CreateDisposableControl<T>();
        window.OnFinalClose += bui.Close;

        var uiSystem = entMan.System<Robust.Client.GameObjects.UserInterfaceSystem>();
        uiSystem.RegisterControl(bui, window);

        if (uiSystem.TryGetPosition(bui.Owner, bui.UiKey, out var position))
            window.Open(position);
        else
            window.OpenCentered();

        return window;
    }
}
