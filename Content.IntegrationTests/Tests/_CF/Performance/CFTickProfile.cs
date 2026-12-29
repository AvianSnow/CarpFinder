using System.Collections.Generic;
using System.Linq;
using Robust.Shared.Profiling;

namespace Content.IntegrationTests.Tests.CF.Performance;

/// <summary>
/// Reads the engine's own profiler (<see cref="ProfManager"/>) a tick at a time: how long every entity system and every
/// <c>CF.*</c> zone took, what it allocated on the server thread, and how often it ran. Zones nest, so a zone's time is
/// also part of whatever called it.
/// </summary>
public sealed class CFTickProfile
{
    public sealed class Row
    {
        /// <summary>One entry for each measured tick, in order. 0 for a tick it did not run in.</summary>
        public readonly List<double> Ms = new();
        public readonly List<long> Bytes = new();
        public readonly List<int> Calls = new();

        public double Average => Ms.Average();
        public double Max => Ms.Max();
        public double P95 => Percentile(Ms, 0.95);
        public double BytesPerTick => Bytes.Average();
        public double CallsPerTick => Calls.Average();
        public int TotalCalls => Calls.Sum();
        public double UsPerCall => TotalCalls == 0 ? 0 : Ms.Sum() * 1000 / TotalCalls;
    }

    public readonly Dictionary<string, Row> Rows = new();
    public int Ticks { get; private set; }

    private long _from;

    /// <summary>Starts from what the profiler has written so far. Call on the instance's thread.</summary>
    public void Begin(ProfManager prof)
    {
        _from = prof.Buffer.LogWriteOffset;
    }

    /// <summary>Adds everything written since the last call as one tick. Call on the instance's thread.</summary>
    public void EndTick(ProfManager prof)
    {
        var buffer = prof.Buffer;
        Assert.That(buffer.LogWriteOffset - _from, Is.LessThan(buffer.LogBuffer.LongLength),
            "The profiler's buffer wrapped round within one tick. Raise prof.buffer_size.");

        foreach (var row in Rows.Values)
        {
            row.Ms.Add(0);
            row.Bytes.Add(0);
            row.Calls.Add(0);
        }

        for (var i = _from; i < buffer.LogWriteOffset; i++)
        {
            ref readonly var log = ref buffer.Log(i);
            int name;
            ProfValue value;
            switch (log.Type)
            {
                case ProfLogType.Value:
                    name = log.Value.StringId;
                    value = log.Value.Value;
                    break;
                case ProfLogType.GroupEnd:
                    name = log.GroupEnd.StringId;
                    value = log.GroupEnd.Value;
                    break;
                default:
                    continue;
            }

            if (value.Type != ProfValueType.TimeAllocSample)
                continue;

            var row = RowFor(prof.GetString(name));
            row.Ms[^1] += value.TimeAllocSample.Time * 1000.0;
            row.Bytes[^1] += value.TimeAllocSample.Alloc;
            row.Calls[^1]++;
        }

        Ticks++;
        _from = buffer.LogWriteOffset;
    }

    /// <summary>Adds a time measured by hand to the tick that just ended.</summary>
    public void Add(string name, double ms)
    {
        if (!Rows.TryGetValue(name, out var row))
        {
            row = Rows[name] = new Row();
            for (var i = 0; i < Ticks; i++)
            {
                row.Ms.Add(0);
                row.Bytes.Add(0);
                row.Calls.Add(0);
            }
        }

        row.Ms[^1] += ms;
        row.Calls[^1]++;
    }

    private Row RowFor(string name)
    {
        if (Rows.TryGetValue(name, out var row))
            return row;

        row = new Row();
        for (var i = 0; i <= Ticks; i++)
        {
            row.Ms.Add(0);
            row.Bytes.Add(0);
            row.Calls.Add(0);
        }

        return Rows[name] = row;
    }

    public static double Percentile(IEnumerable<double> values, double share)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[Math.Min(sorted.Count - 1, (int) (sorted.Count * share))];
    }
}
