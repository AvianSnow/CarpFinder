using Content.Client.CF.Stylesheets;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Character;

public sealed partial class CFJournalPanel : PanelContainer
{
    public CFJournalPanel()
    {
        PanelOverride = CFFlatBox.Bordered(Color.FromHex("#202124"), Color.FromHex("#61513B"));
        HorizontalExpand = true;
    }
}
