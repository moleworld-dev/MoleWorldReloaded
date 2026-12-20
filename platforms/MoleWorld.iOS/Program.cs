using WindEngine.App;
using UIKit;
using Foundation;
using WindEngine;
using WindEngine.Platforms.iOS;
using MoleWorld.Client;

namespace MoleWorld.iOS
{
    internal static class Program
    {
        private static void Main(string[] args)
        {
            UIApplication.Main(args, null, typeof(GameDelegate));
        }
    }

    [Register("GameDelegate")]
    public sealed class GameDelegate : IOSAppDelegate
    {
        protected override IOSHostOptions HostOptions => new() { Width = 1024, Height = 768 };
        protected override Application CreateApp(AppHostServices services) => new ManorApp(services);
    }
}
