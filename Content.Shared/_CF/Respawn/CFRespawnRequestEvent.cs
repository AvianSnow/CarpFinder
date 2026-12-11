using Robust.Shared.Serialization;

namespace Content.Shared.CF.Respawn;

/// <summary>A ghost asks to go back to the lobby, with what it typed to agree to the New Life rule.</summary>
[Serializable, NetSerializable]
public sealed class CFRespawnRequestEvent : EntityEventArgs
{
    public string Phrase = string.Empty;
}
