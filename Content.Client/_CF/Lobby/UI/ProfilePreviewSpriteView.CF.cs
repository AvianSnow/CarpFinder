using Content.Client.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.Preferences;

namespace Content.Client.Lobby.UI.ProfileEditorControls;

public sealed partial class ProfilePreviewSpriteView
{
    /// <summary>
    /// CarpFinder: draws the preview as big as the build's Height and Width, within its PF2e size.
    /// </summary>
    private void ApplyCFBodySize(HumanoidCharacterProfile humanoid)
    {
        if (!EntMan.EntityExists(PreviewDummy))
            return;

        var (height, width) = CFBodySize.Of(_prototypeManager, humanoid.Species, humanoid.CFBuild);
        var size = EntMan.EnsureComponent<CFBodySizeComponent>(PreviewDummy);
        size.Height = height;
        size.Width = width;
        EntMan.System<CFBodySizeSystem>().Apply((PreviewDummy, size));
    }
}
