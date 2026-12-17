using Content.Shared.CF.Airship;
using System.Linq;
using System.Numerics;
using Content.Shared.CF.Adventure;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CF.Airship;

/// <summary>The airship yard console's window: every airship there is, each with a button that calls it.</summary>
public sealed partial class CFAirshipYardWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public event Action<ProtoId<CFAirshipPrototype>>? OnCall;

    public CFAirshipYardWindow()
    {
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("cf-airship-yard-window-title");
        SetSize = new Vector2(460, 300);
        MinSize = new Vector2(360, 200);

        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };

        foreach (var airship in _prototypes.EnumeratePrototypes<CFAirshipPrototype>().OrderBy(a => Loc.GetString(a.Name)))
        {
            var text = new RichTextLabel { HorizontalExpand = true };
            text.SetMessage(FormattedMessage.FromMarkupPermissive(Loc.GetString("cf-airship-entry",
                ("name", Loc.GetString(airship.Name)),
                ("description", Loc.GetString(airship.Description)))));

            var button = new Button { Text = Loc.GetString("cf-airship-yard-window-call") };
            var id = new ProtoId<CFAirshipPrototype>(airship.ID);
            button.OnPressed += _ => OnCall?.Invoke(id);

            list.AddChild(new CFAdventureRow(text, button));
        }

        var scroll = new ScrollContainer
        {
            VerticalExpand = true,
            HScrollEnabled = false,
            ReserveScrollbarSpace = true,
            Margin = new Thickness(4),
        };
        scroll.AddChild(list);
        Contents.AddChild(scroll);
    }
}
