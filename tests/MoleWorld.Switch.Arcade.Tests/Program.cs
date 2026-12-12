using WindEngine.Input;
using WindEngine.App;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Rendering;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MoleWorld.Client;
using StbImageWriteSharp;
using WindEngine;
using WindEngine.Platforms.Switch;

internal static class Program
{
    internal const string Output = "/switch/MoleWorld-arcade-pad";

    [UnmanagedCallersOnly(EntryPoint = "wind_switch_main", CallConvs = [typeof(CallConvCdecl)])]
    private static int Main()
    {
        Directory.CreateDirectory(Output);
        try
        {
            File.WriteAllText(Output + "/result.txt", "Starting");
            using var host = new SwitchHost(services =>
            {
                var pad = new ArcadeGamepadSource(services.Input);
                return new Test(services with { Input = pad }, pad);
            }, new SwitchHostOptions("sdmc:" + Output + "/profile-" + Guid.NewGuid().ToString("N"))
            {
                LogicalWidth = 1024, LogicalHeight = 768, GraphicsBackend = GraphicsBackend.OpenGL,
                SaveMode = SwitchSaveMode.DevelopmentSd
            });
            host.Run();
            return 0;
        }
        catch (Exception ex) { File.WriteAllText(Output + "/result.txt", ex.ToString()); return 1; }
    }
}

internal sealed class Test(AppHostServices services, ArcadeGamepadSource pad) : ManorApp(services)
{
    private int frame;
    private int[]? instructions, focusedExit;
    private void Press(InputGamePadButtons buttons)
    {
        pad.Set(buttons); Input.Poll(TimeSpan.Zero);
        Check(Input.Gamepads[0].Buttons == buttons, "controller polling");
        base.OnUpdate(TimeSpan.Zero);
        pad.Set(0); Input.Poll(TimeSpan.Zero); base.OnUpdate(TimeSpan.Zero);
    }
    private static void Check(bool condition,string what)
    {
        if (!condition) throw new InvalidDataException(what);
    }
    private int[] Capture(string name)
    {
        int[] pixels = new int[FrameImage.Width * FrameImage.Height];
        Render.GraphicsDriver.GetImageData(FrameImage, pixels);
        Check(pixels.Distinct().Take(512).Count() == 512, "Empty GPU frame " + name);
        using var stream = File.Create(Program.Output + "/" + name + ".png");
        new ImageWriter().WritePng(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(),
            FrameImage.Width, FrameImage.Height, ColorComponents.RedGreenBlueAlpha, stream);
        return pixels;
    }

    protected override void OnDraw(DrawingContext graphics,double interpolation)
    {
        base.OnDraw(graphics,interpolation);
        switch (++frame)
        {
            case 5: Press(InputGamePadButtons.A); break;
            case 10: if (InCampaign) Press(InputGamePadButtons.B); break;
            case 16: Check(InManor,"manor"); Press(InputGamePadButtons.RightShoulder); break;
            case 20:
                Check(ActiveFishing?.IsChoosing == true, "fishing help");
                instructions = Capture("instructions");
                Press(InputGamePadButtons.DPadDown);
                break;
            case 24:
                Check(!Capture("trophy").SequenceEqual(instructions!), "D-pad must change trophy artwork");
                Press(InputGamePadButtons.DPadUp);
                break;
            case 28:
                Check(Capture("instructions-restored").SequenceEqual(instructions!), "D-pad must restore help");
                Press(InputGamePadButtons.A);
                break;
            case 32:
                Check(ActiveFishing?.CanCast == true, "start by controller");
                Press(InputGamePadButtons.B);
                break;
            case 36:
                Check(ActiveFishing?.IsPaused == true, "pause by controller");
                Press(InputGamePadButtons.DPadRight);
                break;
            case 40:
                focusedExit = Capture("pause-exit");
                Press(InputGamePadButtons.DPadLeft);
                break;
            case 44:
                Check(!Capture("pause-continue").SequenceEqual(focusedExit!), "pause focus changed");
                Press(InputGamePadButtons.A);
                Check(ActiveFishing?.CanCast == true, "A chose Continue");
                Press(InputGamePadButtons.B);
                Press(InputGamePadButtons.DPadRight);
                Press(InputGamePadButtons.A);
                break;
            case 48:
                Check(InManor && !Game.FishingPending, "A chose Exit");
                File.WriteAllText(Program.Output + "/result.txt",
                    "PASS: polled controller selected trophy, restored help, started fishing, focused both native pause buttons, resumed and exited.");
                RequestExit();
                break;
        }
    }
}
