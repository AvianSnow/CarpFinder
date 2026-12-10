
using Content.Shared.Preferences;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private void SetName(string newName)
    {
        Profile = Profile?.WithName(newName);
        CharacterNameHeading.Text = newName;
        SetDirty();

        if (!IsDirty)
            return;

        SpriteView.SetName(newName);
    }

    private void UpdateNameEdit()
    {
        NameEdit.Text = Profile?.Name ?? "";
        CharacterNameHeading.Text = Profile?.Name ?? "";
    }

    /// <summary>
    /// A name the species' naming rules would give, for the button beside the name.
    /// </summary>
    private void RandomizeName()
    {
        if (Profile == null)
            return;

        var name = HumanoidCharacterProfile.GetName(Profile.Species, Profile.Gender);
        NameEdit.Text = name;
        SetName(name);
    }
}
