using System.Linq;
using Content.Client.Lobby;
using Content.Shared.CF.Preferences;
using Content.Shared.Humanoid.Markings;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Lobby.UI.PremadeHeroes;

/// <summary>
/// The "Premade heroes..." button under the character list. It opens <see cref="CFPremadeHeroWindow"/>, saves the hero
/// picked into the lowest free slot as a new character, and reports that slot so the list can select it.
/// </summary>
public sealed partial class CFPremadeHeroButton : Button
{
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MarkingManager _markings = default!;

    private CFPremadeHeroWindow? _window;

    /// <summary>Raised with the slot the new hero went into.</summary>
    public event Action<int>? Added;

    public CFPremadeHeroButton()
    {
        IoCManager.InjectDependencies(this);
        Text = Loc.GetString("cf-premade-button");
        ToolTip = Loc.GetString("cf-premade-button-tooltip");
        OnPressed += args =>
        {
            OpenWindow();
            args.Event.Handle();
        };
    }

    /// <summary>Greys the button out while every slot is taken.</summary>
    public void SetFull(bool full)
    {
        Disabled = full;
        ToolTip = Loc.GetString(full ? "cf-premade-full" : "cf-premade-button-tooltip");
    }

    private void OpenWindow()
    {
        if (_window is { IsOpen: true })
        {
            _window.MoveToFront();
            return;
        }

        _window = new CFPremadeHeroWindow();
        _window.OnPicked += Add;
        _window.OnClose += () => _window = null;
        _window.OpenCentered();
    }

    private void Add(CFPremadeHeroPrototype hero)
    {
        if (_preferences.Preferences is not { } preferences || _preferences.Settings is not { } settings)
            return;

        var free = Enumerable.Range(0, settings.MaxCharacterSlots)
            .Except(preferences.Characters.Keys)
            .Cast<int?>()
            .FirstOrDefault();

        if (free is not { } slot)
        {
            SetFull(true);
            return;
        }

        _preferences.CreateCharacter(CFPremadeHeroes.CreateProfile(_prototypes, _markings, hero));
        _window?.Close();
        Added?.Invoke(slot);
    }
}
