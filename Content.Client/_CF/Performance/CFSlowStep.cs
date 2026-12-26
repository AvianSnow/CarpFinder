using Robust.Shared.Timing;

namespace Content.Client.CF.Performance;

/// <summary>
/// Times one step of the client's work and writes it to the client's log when it was slow, so a player's log says what
/// their game froze on: <c>using (CFSlowStep.Time("lobby music")) { ... }</c>.
/// </summary>
public sealed class CFSlowStep : IDisposable
{
    /// <summary>A step quicker than this is not worth a line.</summary>
    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(0.1);

    private readonly string _what;
    private readonly Stopwatch _watch = new();

    private CFSlowStep(string what)
    {
        _what = what;
        _watch.Start();
    }

    public static CFSlowStep Time(string what) => new(what);

    public void Dispose()
    {
        if (_watch.Elapsed >= Slow)
            Logger.GetSawmill("cf.freeze").Info($"{_what} took {_watch.Elapsed.TotalSeconds:0.00} seconds.");
    }
}
