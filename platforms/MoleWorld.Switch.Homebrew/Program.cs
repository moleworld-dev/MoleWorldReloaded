using WindEngine.Graphics.Rendering;
using MoleWorld.Client;
using WindEngine;
using WindEngine.Platforms.Switch.Homebrew;

internal static class Program
{
    private static int Main()
    {
        try
        {
            var options = new SwitchHostOptions("sdmc:/switch/MoleWorld")
            {
                LogicalWidth = 1024, LogicalHeight = 768,
                // Let the host try its native renderer and fall back to OpenGL during startup.
                GraphicsBackend = GraphicsBackend.Auto,
                SaveMode = SwitchSaveMode.DevelopmentSd
            };
            using var host = new SwitchHost(services => new ManorApp(services), options);
            host.Run();
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
