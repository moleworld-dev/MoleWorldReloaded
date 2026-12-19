using MoleWorld.Client;
using WindEngine.Platforms.iOS.Legacy;

using LegacyIOSHost host = new(services => new ManorApp(services),
    new LegacyIOSHostOptions
    {
        LogicalWidth = ManorApp.Width,
        LogicalHeight = ManorApp.Height
    });
return host.Run();
