using Content.Shared.CF.Detection;
using Content.Shared.CF.Templates;
using Robust.Client.GameObjects;

namespace Content.Client.CF.Templates;

/// <summary>
/// Draws a templated creature as its templates look: its own sprite colour multiplied by theirs, and faded. The
/// creature's own colour is kept the first time, so the look comes off cleanly with the last template. A creature that
/// can sneak has its fade drawn by <see cref="Content.Client.CF.Detection.CFStealthVisualsSystem"/>, which multiplies
/// this tint by how faint this player sees it, so the two never undo each other.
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
            _sprite.SetColor((ent.Owner, sprite), Faded(ent, state.Own));
        RemComp<CFTemplateLookStateComponent>(ent);
    }

    /// <summary>
    /// The colour a creature is drawn in before any sneaking fade: its own colour and its templates' look. White for
    /// one with no templates.
    /// </summary>
    public Color Tint(EntityUid uid)
    {
        if (!TryComp(uid, out CFTemplateLookStateComponent? state))
            return Color.White;

        var own = state.Own;
        return TryComp(uid, out CFMonsterTemplateComponent? templates) && templates.Look is { } look
            ? new Color(own.R * look.Color.R, own.G * look.Color.G, own.B * look.Color.B, own.A * look.Alpha)
            : own;
    }

    private void Apply(Entity<CFMonsterTemplateComponent> ent)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        if (!TryComp(ent, out CFTemplateLookStateComponent? state))
        {
            state = AddComp<CFTemplateLookStateComponent>(ent);
            // The sneaking fade is not the creature's own colour: stealth draws it over the tint.
            state.Own = HasComp<CFStealthComponent>(ent) ? sprite.Color.WithAlpha(1f) : sprite.Color;
        }

        _sprite.SetColor((ent.Owner, sprite), Faded(ent, Tint(ent)));
    }

    private Color Faded(EntityUid uid, Color color)
    {
        return TryComp(uid, out CFStealthComponent? stealth) ? color.WithAlpha(color.A * stealth.ClientAlpha) : color;
    }
}

/// <summary>Client-only: the colour the creature's sprite had before any template's look.</summary>
[RegisterComponent]
public sealed partial class CFTemplateLookStateComponent : Component
{
    [ViewVariables]
    public Color Own = Color.White;
}
