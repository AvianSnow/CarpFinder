using Content.Client.CF.Lobby.UI.CharacterBuilder;
using Content.Shared.CF.Companions;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Companions;

/// <summary>
/// The window a player chooses a new pet in, the first time they use the Call companion button. It is the lobby's.
/// </summary>
public sealed partial class CFCompanionPickSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private PetEditPopup? _window;

    [SubscribeNetworkEvent]
    private void OnOffered(CFOfferCompanionEvent msg)
    {
        var options = new List<CFPetPrototype>();
        foreach (var id in msg.Options)
        {
            if (_prototypes.TryIndex<CFPetPrototype>(id, out var pet))
                options.Add(pet);
        }

        _window?.Close();
        _window = new PetEditPopup(options, msg.Picked, msg.Name);
        _window.OnFinished += (pet, name) => RaiseNetworkEvent(new CFChooseCompanionEvent(msg.Kind, pet, name));
        _window.OpenCentered();
    }

    [SubscribeLocalEvent]
    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        _window?.Close();
        _window = null;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window?.Close();
        _window = null;
    }
}
