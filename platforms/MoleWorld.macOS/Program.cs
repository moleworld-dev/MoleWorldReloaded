using WindEngine.App;
using AppKit;
using Foundation;
using WindEngine;
using WindEngine.Platforms.macOS;
using MoleWorld.Client;

namespace MoleWorld.macOS
{
    internal static class Program
    {
        private static void Main(string[] args)
        {
            NSApplication.Init();
            NSApplication.SharedApplication.Delegate = new GameDelegate();
            NSApplication.Main(args);
        }
    }

    [Register("GameDelegate")]
    public sealed class GameDelegate : MacOSAppDelegate
    {
        protected override MacOSHostOptions HostOptions => new() { Title = WindEngine.Generated.AppInfo.Title, Width = 1024, Height = 768 };
        protected override Application CreateApp(AppHostServices services) => new ManorApp(services);
    }
}
