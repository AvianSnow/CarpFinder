using Content.Client.CF.Hud;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Stylesheets;

/// <summary>
/// Turns words written in <see cref="CFInk"/> when the UI theme goes from dark to light or back: at once in what is
/// open, and in a window kept shut as it opens.
/// </summary>
[UsedImplicitly]
public sealed class CFInkUiController : UIController
{
    public override void Initialize()
    {
        base.Initialize();
        CFHudPalette.Changed += Repaint;
        UIManager.WindowRoot.OnChildAdded += Turn;
    }

    private void Repaint()
    {
        CFInk.RepaintBoxes();
        Turn(UIManager.WindowRoot);
        Turn(UIManager.StateRoot);
    }

    private static void Turn(Control control)
    {
        // The HUD takes its own colours, and a button's words go with its picture.
        if (control is CFGameHud or CFHudDeck or Button)
            return;

        if (control is Label { FontColorOverride: { } color } label && CFInk.TryTurn(color, out var now))
            label.FontColorOverride = now;

        foreach (var child in control.Children)
            Turn(child);
    }
}
