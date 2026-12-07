using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared.CF.Character;
using Content.Shared.CF.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CF.Lobby.UI.PremadeHeroes;

/// <summary>The list of premade heroes, each with what it is, how it plays, and a button that adds it.</summary>
public sealed partial class CFPremadeHeroWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public event Action<CFPremadeHeroPrototype>? OnPicked;

    public CFPremadeHeroWindow()
    {
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("cf-premade-window-title");
        SetSize = new Vector2(620, 640);
        MinSize = new Vector2(420, 300);

        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 10,
        };

        var intro = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 0, 0, 4) };
        intro.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("cf-premade-window-intro")));
        list.AddChild(intro);

        foreach (var hero in CFPremadeHeroes.All(_prototypes))
        {
            list.AddChild(new PanelContainer { StyleClasses = { StyleClass.HighDivider } });
            list.AddChild(Row(hero));
        }

        var scroll = new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            Margin = new Thickness(6),
        };
        scroll.AddChild(list);
        Contents.AddChild(scroll);
    }

    private Control Row(CFPremadeHeroPrototype hero)
    {
        var text = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
        };

        text.AddChild(new Label { Text = hero.CharacterName, StyleClasses = { StyleClass.LabelHeading } });
        text.AddChild(new Label { Text = Identity(hero), StyleClasses = { StyleClass.LabelSubText } });

        var summary = new RichTextLabel { HorizontalExpand = true };
        summary.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString(hero.Summary)));
        text.AddChild(summary);

        var button = new Button
        {
            Text = Loc.GetString("cf-premade-add", ("name", hero.CharacterName)),
            MinWidth = 130,
        };
        button.OnPressed += _ => OnPicked?.Invoke(hero);

        return new CFPremadeHeroRow(text, button);
    }

    /// <summary>"Human Fighter, Farmhand", from the build's own prototypes so it matches what the builder shows.</summary>
    private string Identity(CFPremadeHeroPrototype hero)
    {
        var ancestry = CFAttributeMath.FindAncestry(_prototypes, hero.Species) is { } a ? Loc.GetString(a.Name) : "";
        var cls = hero.Build.Class is { } classId && _prototypes.TryIndex(classId, out var c) ? Loc.GetString(c.Name) : "";
        var background = hero.Build.Background is { } bgId && _prototypes.TryIndex(bgId, out var b) ? Loc.GetString(b.Name) : "";
        return Loc.GetString("cf-premade-identity", ("ancestry", ancestry), ("class", cls), ("background", background));
    }
}
