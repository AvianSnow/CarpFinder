using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;

namespace Content.IntegrationTests.Tests.CF.Performance;

/// <summary>
/// Notes every method the runtime compiles while it lives, and how long each took. The first time a piece of code runs,
/// the tick that ran it waits for this.
/// </summary>
public sealed class CFJitListener : EventListener
{
    private const EventKeywords Jit = (EventKeywords) 0x10;

    private readonly ConcurrentDictionary<(long Thread, ulong Method), DateTime> _started = new();
    private readonly ConcurrentBag<(double Ms, string Method, long Thread)> _done = new();

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, EventLevel.Verbose, Jit);
    }

    protected override void OnEventWritten(EventWrittenEventArgs args)
    {
        // The base constructor can call this before the fields above are set.
        if (_started == null || _done == null || args.EventName == null || args.Payload == null || args.PayloadNames == null)
            return;

        object Value(string name)
        {
            var at = args.PayloadNames.IndexOf(name);
            return at < 0 ? null : args.Payload[at];
        }

        if (Value("MethodID") is not ulong method)
            return;

        var key = (args.OSThreadId, method);
        if (args.EventName.StartsWith("MethodJittingStarted"))
            _started[key] = args.TimeStamp;
        else if (args.EventName.StartsWith("MethodLoadVerbose") && _started.TryRemove(key, out var start))
            _done.Add(((args.TimeStamp - start).TotalMilliseconds, $"{Value("MethodNamespace")}.{Value("MethodName")}", args.OSThreadId));
    }

    public IEnumerable<(double Ms, string Method, long Thread)> Slowest(int count)
    {
        return _done.OrderByDescending(d => d.Ms).Take(count).ToList();
    }
}
