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
    internal const string Output = "/switch/MoleWorld-verification";

    [UnmanagedCallersOnly(EntryPoint = "wind_switch_main", CallConvs = [typeof(CallConvCdecl)])]
    private static int Main()
    {
        try
        {
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output + "/result.txt", "Starting Switch host");
            var options = new SwitchHostOptions("sdmc:" + Output + "/profile-" + Guid.NewGuid().ToString("N"))
            {
                LogicalWidth = ManorApp.Width, LogicalHeight = ManorApp.Height,
                GraphicsBackend = GraphicsBackend.OpenGL, SaveMode = SwitchSaveMode.DevelopmentSd
            };
            using var host = new SwitchHost(services => new Verification(services), options);
            host.Run();
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Output + "/result.txt", error.ToString());
            return 1;
        }
    }
}

internal sealed class Verification(AppHostServices services) : ManorApp(services)
{
    private int frames;

    protected override void OnDraw(DrawingContext graphics, double interpolation)
    {
        base.OnDraw(graphics, interpolation);
        switch (++frames)
        {
            case 5:
                Capture("title");
                Press(KeyCode.Return);
                break;
            case 7:
                Capture("prologue");
                Press(KeyCode.Escape);
                break;
            case 10:
                Capture("manor");
                if (Storage.UserData.Read("manor/home.bin") is not { Length: > 0 })
                    throw new InvalidDataException("Entering the manor did not produce a save.");
                Press((KeyCode)'J');
                break;
            case 15:
                Capture("story");
                Press(KeyCode.Escape);
                Press((KeyCode)'P');
                break;
            case 20:
                Capture("profile");
                Press(KeyCode.Escape);
                Press((KeyCode)'T');
                break;
            case 25:
                Capture("travel");
                Press(KeyCode.Right);
                Press(KeyCode.Right);
                Press(KeyCode.Return);
                break;
            case 120:
                if (Storage.UserData.Read("manor/winter.bin") is not { Length: > 0 })
                    throw new InvalidDataException("Entering the winter estate did not produce its own save.");
                Capture("winter");
                File.WriteAllText(Program.Output + "/result.txt", "PASS: title, opening prologue, new home, story, profile, travel, winter and both SD saves");
                RequestExit();
                break;
        }
    }

    private void Press(KeyCode key)
    {
        Input.Dispatch(InputEvent.Keyboard(new InputKeyboardState([key])));
        Input.Dispatch(InputEvent.Keyboard(InputKeyboardState.Empty));
    }

    private void Capture(string name)
    {
        var pixels = new int[FrameImage.Width * FrameImage.Height];
        Render.GraphicsDriver.GetImageData(FrameImage, pixels);
        if (pixels.Distinct().Take(512).Count() < 512) throw new InvalidDataException("Empty frame: " + name);
        using var destination = File.Create(Path.Combine(Program.Output, name + ".png"));
        new ImageWriter().WritePng(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(), FrameImage.Width,
            FrameImage.Height, ColorComponents.RedGreenBlueAlpha, destination);
    }
}
