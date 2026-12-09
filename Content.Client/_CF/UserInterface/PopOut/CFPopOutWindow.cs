// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its pop out windows.
using System.Linq;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client.CF.UserInterface.PopOut;

/// <summary>
/// A <see cref="DefaultWindow"/> with a pop out button in its header. Pressing it moves the window's contents
/// into a real desktop window, which can be dragged to another monitor. The controls are moved, not rebuilt,
/// so nothing loses its state. Closing the desktop window closes the window for good: whoever made it takes
/// the contents back in <see cref="OnFinalClose"/> if they are to live on.
/// </summary>
public abstract class CFPopOutWindow : DefaultWindow, ICFPopOutWindow
{
    /// <summary>
    /// The control that moves out into the desktop window.
    /// </summary>
    protected abstract Control PopOutContent { get; }

    public event Action? OnFinalClose;

    /// <summary>
    /// Raised right after the contents moved into the desktop window.
    /// </summary>
    public event Action? OnPopOut;

    public bool IsPoppedOut => _popOutWindow != null;

    private OSWindow? _popOutWindow;
    private bool _poppingOut;
    private bool _forceClose;

    protected CFPopOutWindow()
    {
        OnClose += () =>
        {
            // Closing the in-game window to pop out is not closing for good.
            if (!_poppingOut)
                OnFinalClose?.Invoke();
        };

        if (!WindowHeader.Children.OfType<BoxContainer>().TryFirstOrDefault(out var header))
            return;

        var button = CFPopOutHelper.MakeButton();
        button.OnPressed += _ => PopOut();
        header.AddChild(button);
        // Before the close button.
        button.SetPositionInParent(header.ChildCount - 2);
    }

    /// <summary>
    /// Moves the contents into a desktop window and shuts the in-game one.
    /// </summary>
    public void PopOut()
    {
        if (IsPoppedOut || !IsOpen)
            return;

        var content = PopOutContent;
        var size = Size;

        _poppingOut = true;
        content.Orphan();
        Close();
        _poppingOut = false;

        _popOutWindow = CFPopOutHelper.Show(Title ?? string.Empty, size, content, OnPopOutClosed, ShouldCancelClose);
        OnPopOut?.Invoke();
    }

    private void OnPopOutClosed()
    {
        _popOutWindow = null;

        // The desktop window is gone: its children must not go with it.
        if (!PopOutContent.Disposed)
            PopOutContent.Orphan();

        OnFinalClose?.Invoke();
    }

    public override void Close()
    {
        if (!_poppingOut && IsOpen && ShouldCancelClose())
            return;

        base.Close();
    }

    /// <summary>
    /// Shuts the window, in game or on the desktop, without asking <see cref="CancelClose"/>.
    /// </summary>
    public void ForceClose()
    {
        _forceClose = true;
        if (_popOutWindow is { } popOut)
            popOut.Close();
        else
            Close();
        _forceClose = false;
    }

    private bool ShouldCancelClose() => !_forceClose && CancelClose();

    /// <summary>
    /// Asked before the window closes, in game or as a desktop window: returning true keeps it open.
    /// Subclasses use it to ask about unsaved changes first.
    /// </summary>
    protected virtual bool CancelClose() => false;

    public void DisposePopOut() => _popOutWindow?.Close();
}
