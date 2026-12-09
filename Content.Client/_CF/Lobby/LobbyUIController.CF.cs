// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its character editor window.
// Changed for CarpFinder: a plain window with a maximize button, without Starlight's pop out to a desktop window.
using System.Linq;
using System.Numerics;
using Content.Client.Lobby.UI;
using Content.Shared.CF;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby;

public sealed partial class LobbyUIController
{
    private CFCharacterSetupWindow? _characterSetupWindow;

    /// <summary>
    /// Opens character setup in a window over the lobby. There is one <see cref="CharacterSetupGui"/>: it waits
    /// in the lobby's hidden <c>CharacterSetupState</c> while the window is shut.
    /// </summary>
    public void OpenCharacterSetupWindow()
    {
        if (_characterSetupWindow is { IsOpen: true })
        {
            _characterSetupWindow.MoveToFront();
            return;
        }

        ReloadCharacterSetup();
        var (characterGui, _) = EnsureGui();
        characterGui.Orphan();

        var window = new CFCharacterSetupWindow(characterGui, RequestCloseCharacterSetup)
        {
            Title = Loc.GetString("character-setup-gui-character-setup-label"),
            SetSize = new Vector2(1200, 720),
            MinSize = new Vector2(960, 560),
        };
        window.Contents.AddChild(characterGui);

        window.OnClose += () =>
        {
            // Take the gui back, so it is not disposed with the window.
            characterGui.Orphan();
            if (_stateManager.CurrentState is LobbyState lobby)
                lobby.Lobby?.CharacterSetupState.AddChild(characterGui);

            if (_characterSetupWindow == window)
                _characterSetupWindow = null;
        };

        _characterSetupWindow = window;
        window.OpenCentered();

        if (_configurationManager.GetCVar(CFCVars.CharacterSetupMaximized))
            window.SetMaximized(true);

        window.MaximizedChanged += maximized =>
        {
            _configurationManager.SetCVar(CFCVars.CharacterSetupMaximized, maximized);
            _configurationManager.SaveToFile();
        };
    }

    /// <summary>
    /// Asks to save unsaved changes. True when it asked, which keeps the window open until the player answers.
    /// </summary>
    private bool RequestCloseCharacterSetup()
    {
        if (_profileEditor?.Profile == null || !_profileEditor.IsDirty)
            return false;

        OpenSavePanel();
        return true;
    }

    /// <summary>
    /// Shuts the character setup window without asking about unsaved changes.
    /// </summary>
    public void CloseCharacterSetupWindow()
    {
        var window = _characterSetupWindow;
        _characterSetupWindow = null;
        window?.ForceClose();
    }

    private sealed class CFCharacterSetupWindow : DefaultWindow
    {
        private const string MaximizeIcon = "/Textures/_Starlight/Interface/Nano/maximize.png";
        private const string RestoreIcon = "/Textures/_Starlight/Interface/Nano/restore.png";

        private readonly CharacterSetupGui _gui;
        private readonly Func<bool> _requestClose;

        private TextureButton? _maximizeButton;
        private bool _maximized;
        private bool _forceClose;
        private Vector2 _restorePosition;
        private Vector2 _restoreSize;
        private Vector2 _fittedTo;

        /// <summary>
        /// Raised when the player fills the screen with the window or puts it back, to remember for next time.
        /// </summary>
        public event Action<bool>? MaximizedChanged;

        public CFCharacterSetupWindow(CharacterSetupGui gui, Func<bool> requestClose)
        {
            _gui = gui;
            _requestClose = requestClose;

            // The window has its own title and close button.
            gui.HeaderBar.Visible = false;
            OnClose += () => _gui.HeaderBar.Visible = true;

            AddMaximizeButton();
        }

        private void AddMaximizeButton()
        {
            if (!WindowHeader.Children.OfType<BoxContainer>().TryFirstOrDefault(out var header))
                return;

            _maximizeButton = new TextureButton
            {
                // Coloured like the close button beside it.
                StyleClasses = { StyleClassWindowCloseButton },
                TexturePath = MaximizeIcon,
                VerticalAlignment = VAlignment.Center,
                ToolTip = Loc.GetString("cf-window-maximize"),
                Margin = new Thickness(0, 0, 6, 0),
            };
            _maximizeButton.OnPressed += _ => SetMaximized(!_maximized);
            header.AddChild(_maximizeButton);
            // Before the close button.
            _maximizeButton.SetPositionInParent(header.ChildCount - 2);
        }

        public void SetMaximized(bool maximized)
        {
            if (Parent == null || _maximizeButton == null || maximized == _maximized)
                return;

            _maximized = maximized;
            if (maximized)
            {
                // Opened full screen, the window has not been laid out yet: put it back at its set size, centred.
                _restoreSize = Size.X > 0 && Size.Y > 0 ? Size : SetSize;
                _restorePosition = Size.X > 0 && Size.Y > 0 ? Position : (Parent.Size - _restoreSize) / 2;
                Fit();
            }
            else
            {
                SetSize = _restoreSize;
                LayoutContainer.SetPosition(this, _restorePosition);
            }

            _maximizeButton.TexturePath = maximized ? RestoreIcon : MaximizeIcon;
            _maximizeButton.ToolTip = Loc.GetString(maximized ? "cf-window-restore" : "cf-window-maximize");
            MaximizedChanged?.Invoke(maximized);
        }

        private void Fit()
        {
            if (Parent == null)
                return;

            _fittedTo = Parent.Size;
            SetSize = Parent.Size;
            LayoutContainer.SetPosition(this, Vector2.Zero);
        }

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);

            // Stays full screen when the game window is resized.
            if (_maximized && Parent != null && Parent.Size != _fittedTo)
                Fit();
        }

        /// <summary>
        /// Shuts the window without asking about unsaved changes, once they are saved or thrown away.
        /// </summary>
        public void ForceClose()
        {
            _forceClose = true;
            Close();
        }

        public override void Close()
        {
            if (!_forceClose && _requestClose())
                return;

            base.Close();
        }
    }
}
