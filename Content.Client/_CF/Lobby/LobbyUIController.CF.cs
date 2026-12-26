// Ported from Starlight (https://github.com/ss14Starlight/space-station-14), its character editor window.
// It has a maximize button, and a pop out button that moves the editor into a desktop window.
using System.Linq;
using System.Numerics;
using Content.Client.CF.UserInterface.PopOut;
using Content.Client.Lobby.UI;
using Content.Shared.CF;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby;

public sealed partial class LobbyUIController
{
    private CFCharacterSetupWindow? _characterSetupWindow;

    /// <summary>
    /// The lobby opened, or the player's characters arrived: fills in the character card. The editor is only loaded
    /// again when there is one. Building it takes half a second on a fast computer and several on an old laptop, which
    /// froze on every join, so it waits for <see cref="OpenCharacterSetupWindow"/>.
    /// </summary>
    private void RefreshLobby()
    {
        if (_characterSetup != null)
            ReloadCharacterSetup();
        else
            RefreshLobbyPreview();
    }

    /// <summary>
    /// Opens character setup in a window over the lobby. There is one <see cref="CharacterSetupGui"/>: it waits
    /// in the lobby's hidden <c>CharacterSetupState</c> while the window is shut.
    /// </summary>
    public void OpenCharacterSetupWindow()
    {
        if (_characterSetupWindow is { } open && (open.IsOpen || open.IsPoppedOut))
        {
            if (open.IsOpen)
                open.MoveToFront();
            return;
        }

        ReloadCharacterSetup();
        var (characterGui, _) = EnsureGui();
        characterGui.Orphan();

        var window = new CFCharacterSetupWindow(characterGui, RequestCloseCharacterSetup)
        {
            Title = Loc.GetString("character-setup-gui-character-setup-label"),
            SetSize = new Vector2(1200, 720),
            MinSize = new Vector2(800, 520),
        };
        window.Contents.AddChild(characterGui);

        window.OnFinalClose += () =>
        {
            // Take the gui back, so it is not disposed with the window, in game or on the desktop.
            characterGui.Orphan();
            if (_stateManager.CurrentState is LobbyState lobby)
                lobby.Lobby?.CharacterSetupState.AddChild(characterGui);

            if (_characterSetupWindow == window)
                _characterSetupWindow = null;
        };

        _characterSetupWindow = window;
        window.OpenCentered();

        // A screen the window does not fit on, such as a Steam Deck's 1280 by 800: fill it. Not remembered.
        var roomy = window.Parent is not { } screen
                    || screen.Size.X >= window.SetSize.X + SmallScreenMargin && screen.Size.Y >= window.SetSize.Y + SmallScreenMargin;
        if (!roomy || _configurationManager.GetCVar(CFCVars.CharacterSetupMaximized))
            window.SetMaximized(true);

        window.MaximizedChanged += maximized =>
        {
            _configurationManager.SetCVar(CFCVars.CharacterSetupMaximized, maximized);
            _configurationManager.SaveToFile();
        };
    }

    /// <summary>
    /// A window this close to the screen's size opens filling it.
    /// </summary>
    private const float SmallScreenMargin = 100;

    /// <summary>
    /// The Characters button in the editor's header shows and hides the character list. Picking a character
    /// hides it, so the builder has the whole width, and the choice is remembered.
    /// </summary>
    private void SetUpCharacterList(CharacterSetupGui gui, HumanoidProfileEditor editor)
    {
        ShowCharacterList(_configurationManager.GetCVar(CFCVars.CharacterListShown), remember: false);
        editor.CharacterListButton.OnToggled += args => ShowCharacterList(args.Pressed);
        gui.SelectCharacter += _ => ShowCharacterList(false);
        // Tabs that fill the window take the list's room too, and give it back as it was.
        editor.TabsExpandedChanged += expanded =>
            ShowCharacterList(!expanded && _configurationManager.GetCVar(CFCVars.CharacterListShown), remember: false);
    }

    /// <summary>
    /// Shows or hides the character list beside the editor.
    /// </summary>
    public void ShowCharacterList(bool shown, bool remember = true)
    {
        if (_characterSetup is not { } gui || _profileEditor is not { } editor)
            return;

        gui.CharacterList.Visible = shown;
        gui.CharacterListDivider.Visible = shown;
        editor.CharacterListButton.Pressed = shown;

        if (remember && _configurationManager.GetCVar(CFCVars.CharacterListShown) != shown)
        {
            _configurationManager.SetCVar(CFCVars.CharacterListShown, shown);
            _configurationManager.SaveToFile();
        }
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

    private sealed class CFCharacterSetupWindow : CFPopOutWindow
    {
        protected override Control PopOutContent => _gui;

        private const string MaximizeIcon = "/Textures/_Starlight/Interface/Nano/maximize.png";
        private const string RestoreIcon = "/Textures/_Starlight/Interface/Nano/restore.png";

        private readonly CharacterSetupGui _gui;
        private readonly Func<bool> _requestClose;

        private TextureButton? _maximizeButton;
        private bool _maximized;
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

            // The window has its own title and close button. A desktop window has neither.
            gui.HeaderBar.Visible = false;
            OnPopOut += () => _gui.HeaderBar.Visible = true;
            OnFinalClose += () => _gui.HeaderBar.Visible = true;

            AddMaximizeButton();
        }

        private void AddMaximizeButton()
        {
            if (!WindowHeader.Children.OfType<BoxContainer>().TryFirstOrDefault(out var header))
                return;

            _maximizeButton = new TextureButton
            {
                StyleClasses = { CFPopOutHelper.HeaderButtonStyleClass },
                TexturePath = MaximizeIcon,
                VerticalAlignment = VAlignment.Center,
                ToolTip = Loc.GetString("cf-window-maximize"),
                Margin = new Thickness(0, 0, 6, 0),
            };
            _maximizeButton.OnPressed += _ => SetMaximized(!_maximized);
            header.AddChild(_maximizeButton);
            // Before the pop out and close buttons.
            _maximizeButton.SetPositionInParent(header.ChildCount - 3);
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
        /// Asks about unsaved changes, for the in-game window and the desktop one alike.
        /// </summary>
        protected override bool CancelClose() => _requestClose();
    }
}
