using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

/// <summary>
/// CarpFinder: the button left of the tab row. It hides the editor's header, the ABCJ panel and the character
/// list, so the tabs (Appearance, Body, Shop, Weapons, Defense, Gear, Spells, Pets) fill the whole window, and
/// brings them back when pressed again. Save, Reset and ••• move to the right end of the tab row meanwhile.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private const string ExpandIcon = "/Textures/_Starlight/Interface/Nano/maximize.png";
    private const string CollapseIcon = "/Textures/_Starlight/Interface/Nano/restore.png";

    private bool _tabsExpanded;

    public bool TabsExpanded => _tabsExpanded;

    /// <summary>
    /// Raised when the tabs fill the window or stop filling it. The lobby hides the character list with it.
    /// </summary>
    public event Action<bool>? TabsExpandedChanged;

    private void InitializeExpand()
    {
        ExpandTabsButton.OnPressed += _ => SetTabsExpanded(!_tabsExpanded);
        RefreshExpandButton();
    }

    public void SetTabsExpanded(bool expanded)
    {
        if (_tabsExpanded == expanded)
            return;

        _tabsExpanded = expanded;
        CharacterBuilderHeader.Visible = !expanded;
        MoveActions(expanded);
        RefreshSummaryPanel();
        RefreshExpandButton();
        TabsExpandedChanged?.Invoke(expanded);
    }

    /// <summary>
    /// The ABCJ panel shows unless the tabs fill the window or the Body button has it hidden.
    /// </summary>
    private void RefreshSummaryPanel()
    {
        CharacterBuilderSummaryPanel.Visible = !_tabsExpanded && !_bodyFocus;
    }

    /// <summary>
    /// Save, Reset and ••• live in the header, which the expanded tabs hide: they sit in a row beside the tabs then.
    /// </summary>
    private void MoveActions(bool expanded)
    {
        CharacterBuilderActions.Orphan();
        CharacterBuilderActions.Orientation = expanded
            ? BoxContainer.LayoutOrientation.Horizontal
            : BoxContainer.LayoutOrientation.Vertical;

        if (expanded)
        {
            ExpandedActions.AddChild(CharacterBuilderActions);
        }
        else
        {
            CharacterSave.AddChild(CharacterBuilderActions);
            CharacterBuilderActions.SetPositionInParent(0);
        }

        ExpandedActions.Visible = expanded;
    }

    private void RefreshExpandButton()
    {
        ExpandTabsButton.TexturePath = _tabsExpanded ? CollapseIcon : ExpandIcon;
        ExpandTabsButton.ToolTip = Loc.GetString(_tabsExpanded ? "cf-editor-collapse-tabs" : "cf-editor-expand-tabs");
    }
}
