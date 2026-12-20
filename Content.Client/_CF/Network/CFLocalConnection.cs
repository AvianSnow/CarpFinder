namespace Content.Client.CF.Network;

/// <summary>
/// Robust 299 can complete a cancelled connection twice when both loopback addresses
/// answer in the same frame. Give an explicit localhost connection one endpoint.
/// </summary>
public static class CFLocalConnection
{
    public static string Address(string address)
    {
        const string host = "localhost";
        var start = address.StartsWith("udp://", StringComparison.OrdinalIgnoreCase) ? 6 : 0;
        var end = start + host.Length;
        if (!address[start..].StartsWith(host, StringComparison.OrdinalIgnoreCase) ||
            address.Length > end && address[end] is not (':' or '/'))
            return address;

        return address[..start] + "127.0.0.1" + address[end..];
    }

    public static string[] LaunchArguments(string[] args)
    {
        var address = Array.LastIndexOf(args, "--connect-address");
        if (address >= 0)
        {
            if (address + 1 < args.Length)
                args[address + 1] = Address(args[address + 1]);
        }
        else if (Array.IndexOf(args, "--connect") >= 0)
        {
            return [.. args, "--connect-address", "127.0.0.1"];
        }

        return args;
    }
}
