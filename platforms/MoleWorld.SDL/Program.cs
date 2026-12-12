using MoleWorld.Client;
using MoleWorld.Platforms;
using WindEngine.Platforms.SDL;

var launch = DesktopLaunch.Parse(args);
if (launch is null) return 2;
var defaults = SdlWindowOptions.ForGame("摩尔庄园", "MoleWorld");
var options = defaults with
{
    Width = ManorApp.Width,
    Height = ManorApp.Height,
    NotificationLaunchArguments = launch.DataRoot == null ? [] : ["--data-root", launch.DataRoot],
    StorageDirectory = launch.DataRoot ?? defaults.StorageDirectory
};
using var instance = ManorDesktopInstance.Open(options.StorageDirectory, launch.NotificationUri);
if (!instance.IsPrimary) return instance.Forwarded ? 0 : 1;
using var host = new SdlHost(options);
host.Run(services =>
{
    string iconPath = Path.Combine(AppContext.BaseDirectory, "AppIcon.png");
    if (File.Exists(iconPath)) host.SetIcon(File.ReadAllBytes(iconPath), 1024, 1024);
    var app = new ManorApp(services) { FrameLimit = launch.Frames };
    instance.Attach(host.NativeVideoWindowHandle, app.Notifications, SdlNotifications.TryDecodeActivation);
    return app;
});
return 0;
