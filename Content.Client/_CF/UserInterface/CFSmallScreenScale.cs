using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client.CF.UserInterface;

/// <summary>
/// With the UI scale on Automatic, a low screen such as a Steam Deck's gets 75%, so the HUD and windows fit. A scale the
/// player picked is left alone. The engine already scales the main window down between two cutoffs, by a line from one
/// to the other: this moves the line so that it gives the scale wanted here.
/// </summary>
[UsedImplicitly]
public sealed partial class CFSmallScreenScale : UIController
{
    /// <summary>A window lower than this is a small one.</summary>
    public const float SmallHeight = 900f;

    public const float SmallScale = 0.75f;

    /// <summary>The cutoffs stock sets, in its entry point and its screens.</summary>
    public static readonly Vector2i StockLow = new(520, 240);
    public static readonly Vector2i StockUpper = new(1080, 770);

    private const int Steps = 1000;

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private (Vector2i Size, float Content, float Chosen) _seen;
    private int _upper;

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var window = _clyde.MainWindow;
        var now = (window.RenderTarget.Size, window.ContentScale.X, _cfg.GetCVar(CVars.DisplayUIScale));
        if (now == _seen && _cfg.GetCVar(CVars.ResAutoScaleUpperY) == _upper)
            return;

        _seen = now;
        var (low, upper) = Cutoffs(now.Item1, now.Item2, now.Item3);
        _upper = upper.Y;

        // The upper ones first: the two are never the same in between.
        _cfg.SetCVar(CVars.ResAutoScaleUpperX, upper.X);
        _cfg.SetCVar(CVars.ResAutoScaleUpperY, upper.Y);
        _cfg.SetCVar(CVars.ResAutoScaleLowX, low.X);
        _cfg.SetCVar(CVars.ResAutoScaleLowY, low.Y);
    }

    /// <param name="content">How much the operating system enlarges everything.</param>
    /// <param name="chosen">The UI scale option, 0 for Automatic.</param>
    public static (Vector2i Low, Vector2i Upper) Cutoffs(Vector2i window, float content, float chosen)
    {
        if (chosen != 0f || window.Y <= 0 || window.Y >= SmallHeight * Math.Max(1f, content))
            return (StockLow, StockUpper);

        // Stock's own is kept where it is smaller still.
        var stock = Math.Min((window.X - StockLow.X) / (float) (StockUpper.X - StockLow.X),
            (window.Y - StockLow.Y) / (float) (StockUpper.Y - StockLow.Y));
        var share = (int) MathF.Round(Math.Clamp(Math.Min(stock, SmallScale), 0f, 1f) * Steps);
        return (new Vector2i(0, window.Y - share), new Vector2i(1, window.Y - share + Steps));
    }

    /// <summary>The share of the full scale the engine makes of these cutoffs.</summary>
    public static float ScaleFor(Vector2i window, Vector2i low, Vector2i upper)
    {
        return Math.Clamp(Math.Min((window.X - low.X) / (float) (upper.X - low.X), (window.Y - low.Y) / (float) (upper.Y - low.Y)),
            0.5f, 1f);
    }
}
