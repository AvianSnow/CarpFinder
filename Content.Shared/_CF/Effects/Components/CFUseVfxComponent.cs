using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Effects;

/// <summary>
/// On an action: an effect entity put on its user as it is used, such as the ring of an owlbear's screech. It follows
/// the user and removes itself. For what an area leaves on its tiles, use <see cref="CFAreaFillComponent"/>. Only for
/// show. <see cref="CFVfxSystem.Use"/> spawns it.
/// </summary>
[RegisterComponent]
public sealed partial class CFUseVfxComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Effect;
}
