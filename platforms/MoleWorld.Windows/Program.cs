using WindEngine.Graphics.Rendering;
using MoleWorld.Client;
using MoleWorld.Platforms;
using MoleWorld.Windows;
using WindEngine;
using WindEngine.Platforms.Windows;

var launch = DesktopLaunch.Parse(args);
if (launch is null) return 2;
var dataRoot = launch.DataRoot ?? Path.Combine(WindowsHost.GetGameDataRoot(WindEngine.Generated.AppInfo.Id), WindowsPlayerProfile.DirectoryName);
if (launch.NotificationUri != null && !WindowsNotifications.TryDecodeActivation(dataRoot, launch.NotificationUri, out _)) return 2;
using var instance = ManorDesktopInstance.Open(dataRoot, launch.NotificationUri);
if (!instance.IsPrimary) return instance.Forwarded ? 0 : 1;
if (launch.DataRoot == null) WindowsPlayerProfile.ImportPrevious(Path.GetDirectoryName(dataRoot)!);
var graphicsBackend = OperatingSystem.IsWindowsVersionAtLeast(6, 1) ? GraphicsBackend.Direct3D11 : GraphicsBackend.Direct3D9;
var options = new WindowOptions(WindEngine.Generated.AppInfo.Title, dataRoot)
{
    Width = ManorApp.Width,
    Height = ManorApp.Height,
    Backend = graphicsBackend,
    NotificationLaunchArguments = launch.DataRoot == null ? [] : ["--data-root", dataRoot]
};
using var host = new WindowsHost(options);
host.Run(services =>
{
    var app = new ManorApp(services) { FrameLimit = launch.Frames };
    instance.Attach(host.WindowHandle, app.Notifications, WindowsNotifications.TryDecodeActivation);
    return app;
});
return 0;
