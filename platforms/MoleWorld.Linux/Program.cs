using WindEngine.Graphics.Rendering;
using MoleWorld.Client;
using MoleWorld.Platforms;
using WindEngine;
using WindEngine.Platforms.Linux;

var launch = DesktopLaunch.Parse(args);
if (launch is null) return 2;

var windowSystem = Environment.GetEnvironmentVariable("MOLEWORLD_NATIVE_WINDOW_SYSTEM")?.ToLowerInvariant();
bool nativeWayland = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))
    || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_SOCKET"));
LinuxWindowSystem window = windowSystem switch
{
    null or "" or "auto" => nativeWayland ? LinuxWindowSystem.Wayland : LinuxWindowSystem.X11,
    "x11" => LinuxWindowSystem.X11,
    "wayland" => LinuxWindowSystem.Wayland,
    _ => throw new ArgumentException("MOLEWORLD_NATIVE_WINDOW_SYSTEM must be auto, x11, or wayland.")
};
GraphicsBackend graphics = Environment.GetEnvironmentVariable("MOLEWORLD_NATIVE_GRAPHICS")?.ToLowerInvariant() switch
{
    null or "" or "auto" => GraphicsBackend.Auto,
    "gles" => GraphicsBackend.OpenGLES,
    "gl" => GraphicsBackend.OpenGL,
    "vulkan" => GraphicsBackend.Vulkan,
    _ => throw new ArgumentException("MOLEWORLD_NATIVE_GRAPHICS must be auto, gles, gl, or vulkan.")
};

var host = new LinuxHost(new()
{
    Title = "摩尔庄园",
    ApplicationId = "MoleWorld",
    StorageDirectory = launch.DataRoot,
    Width = ManorApp.Width,
    Height = ManorApp.Height,
    WindowSystem = window,
    Backend = graphics
});
host.Run(services =>
{
    string iconPath = Path.Combine(AppContext.BaseDirectory, "AppIcon.png");
    if (File.Exists(iconPath)) host.SetIcon(File.ReadAllBytes(iconPath), 256, 256);
    return new ManorApp(services) { FrameLimit = launch.Frames };
});
return 0;
