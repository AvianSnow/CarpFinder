using Content.Shared.CF.Templates;
using Robust.Client.GameObjects;

namespace Content.Client.CF.Templates;

/// <summary>
/// Draws a templated creature as its templates look: its own sprite colour multiplied by theirs, and faded. The
/// creature's own colour is kept the first time, so the look comes off cleanly with the last template.
/// </summary>
public sealed partial class CFTemplateLookSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<CFMonsterTemplateComponent> ent, ref ComponentStartup args) => Apply(ent);

    [SubscribeLocalEvent]
    private void OnState(Entity<CFMonsterTemplateComponent> ent, ref AfterAutoHandleStateEvent args) => Apply(ent);

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<CFMonsterTemplateComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp(ent, out CFTemplateLookStateComponent? state))
            return;

        if (TryComp(ent, out SpriteComponent? sprite))
            _sprite.SetColor((ent.Owner, sprite), state.Own);
        RemComp<CFTemplateLookStateComponent>(ent);
    }

    private void Apply(Entity<CFMonsterTemplateComponent> ent)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        if (!TryComp(ent, out CFTemplateLookStateComponent? state))
        {
            state = AddComp<CFTemplateLookStateComponent>(ent);
            state.Own = sprite.Color;
        }

        var own = state.Own;
        var color = ent.Comp.Look is { } look
            ? new Color(own.R * look.Color.R, own.G * look.Color.G, own.B * look.Color.B, own.A * look.Alpha)
            : own;
        _sprite.SetColor((ent.Owner, sprite), color);
    }
}

/// <summary>Client-only: the colour the creature's sprite had before any template's look.</summary>
[RegisterComponent]
public sealed partial class CFTemplateLookStateComponent : Component
{
    [ViewVariables]
    public Color Own = Color.White;
}
