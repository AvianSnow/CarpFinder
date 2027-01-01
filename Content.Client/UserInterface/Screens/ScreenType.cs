namespace Content.Client.UserInterface.Screens;

public enum ScreenType
{
    /// <summary>
    ///     The modern SS14 user interface.
    /// </summary>
    Default,
    /// <summary>
    ///     The classic SS13 user interface.
    /// </summary>
    Separated,
    // CarpFinder: the HUD in a bar down the left side (CFSideGameScreen)
    Rack,
    FullView,
    TwoSides,
    /// <summary>Our HUD along the bottom (CFCarpFinderGameScreen). Default is stock's.</summary>
    CarpFinder,
    // CarpFinder end
}
