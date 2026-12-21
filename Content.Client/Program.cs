using Content.Client.CF.Network;
using Robust.Client;

namespace Content.Client
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            ContentStart.Start(CFLocalConnection.LaunchArguments(args)); // CarpFinder: match the main menu's loopback handling.
        }
    }
}
