using System.Numerics;
using Robust.Client.UserInterface;

namespace Content.Client.Lobby.UI;

/// <summary>
/// CarpFinder: the Appearance tab shows the body as large as the Body tab draws it, with the rotate arrows and
/// Show clothes. It is the header's preview, moved into the tab while the tab is open and back after.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    /// <summary>
    /// The scale the header draws the body at.
    /// </summary>
    private static readonly Vector2 HeaderPreviewScale = new(3, 3);

    /// <summary>
    /// The scale on the Appearance tab: the Body tab's body preview draws at 7.
    /// </summary>
    private static readonly Vector2 AppearancePreviewScale = new(7, 7);

    public bool AppearanceTabVisible => TabContainer.CurrentTab == DetailsTab;

    /// <summary>
    /// Puts the preview on the Appearance tab while it is open, otherwise in the header, which hides it on the
    /// Body tab as that tab draws its own body.
    /// </summary>
    private void RefreshPreviewPlace()
    {
        var onAppearance = AppearanceTabVisible;
        Control slot = onAppearance ? AppearancePreviewSlot : SpriteViewer;
        if (CharacterBuilderSprite.Parent != slot)
        {
            CharacterBuilderSprite.Orphan();
            slot.AddChild(CharacterBuilderSprite);
        }

        SpriteView.Scale = onAppearance ? AppearancePreviewScale : HeaderPreviewScale;
        SpriteViewer.Visible = !onAppearance && !BodyTabVisible;
    }
}
