namespace Content.Shared.CF.Adventure;

/// <summary>
/// The fights set out in a voyage's world for the crew aboard as its course was set. Should the crew be another by the
/// time the airship jumps, they are all set out again for it (<see cref="Again"/>): nobody has seen the world yet.
/// </summary>
public sealed class CFMuster
{
    private readonly List<(Func<int, int, List<EntityUid>> Fight, List<EntityUid> Standing)> _fights = new();

    /// <summary>
    /// Sets out a fight for a crew of this level and size, and remembers it when there is a muster.
    /// <paramref name="fight"/> takes the level and size and returns what it spawned.
    /// </summary>
    public static void SetOut(CFMuster? muster, int level, int size, Func<int, int, List<EntityUid>> fight)
    {
        var standing = fight(level, size);
        muster?._fights.Add((fight, standing));
    }

    /// <summary>Takes every fight away with <paramref name="delete"/>, then sets each out for the new crew.</summary>
    public void Again(int level, int size, Action<EntityUid> delete)
    {
        foreach (var (_, standing) in _fights)
        {
            standing.ForEach(delete);
        }

        for (var i = 0; i < _fights.Count; i++)
        {
            var fight = _fights[i].Fight;
            _fights[i] = (fight, fight(level, size));
        }
    }
}
