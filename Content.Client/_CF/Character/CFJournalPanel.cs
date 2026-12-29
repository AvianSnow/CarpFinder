using Content.Client.CF.Stylesheets;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Character;

public sealed partial class CFJournalPanel : PanelContainer
{
    public CFJournalPanel()
    {
        PanelOverride = CFInk.Panel("#202124", "#61513B");
        HorizontalExpand = true;
    }
}
