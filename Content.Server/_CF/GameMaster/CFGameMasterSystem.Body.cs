using Content.Shared.CF.Character;

namespace Content.Server.CF.GameMaster;

public sealed partial class CFGameMasterSystem
{
    /// <summary>
    /// Moves the character into a new body of <paramref name="species"/>. Not built yet: an ancestry change is refused.
    /// </summary>
    public bool TrySwapBody(EntityUid old, string species, CFCharacterBuildData build, out EntityUid body)
    {
        body = old;
        return false;
    }
}
