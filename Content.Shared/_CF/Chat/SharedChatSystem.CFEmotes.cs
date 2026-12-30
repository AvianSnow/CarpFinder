using System.Diagnostics.CodeAnalysis;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared.Chat;

public abstract partial class SharedChatSystem
{
    private static readonly ProtoId<EmoteSoundsPrototype> CFSharedEmotes = "CFSharedEmotes";

    /// <summary>
    /// The sound of an emote that a voice has none of its own for, so that everyone can weh.
    /// </summary>
    private bool TryGetCFSharedSound(string emoteId, [NotNullWhen(true)] out SoundSpecifier? sound)
    {
        sound = null;
        return ProtoMan.Resolve(CFSharedEmotes, out var shared) && shared.Sounds.TryGetValue(emoteId, out sound);
    }
}
