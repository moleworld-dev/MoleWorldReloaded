using WindEngine.App;
using WindEngine.Graphics.Drawing;
using System.Runtime.InteropServices;
using MoleWorld.Client;
using StbImageWriteSharp;
using WindEngine;

internal sealed class SnowVerification(AppHostServices services, string images) : ManorApp(services)
{
    private int frame;
    private bool guest;
    internal bool Completed { get; private set; }

    protected override void OnInitialize()
    {
        base.OnInitialize();
        RunWhenInactive = true;
    }

    protected override void OnUpdate(TimeSpan elapsed) => base.OnUpdate(TimeSpan.FromSeconds(1d / 20));

    protected override void OnDraw(DrawingContext graphics, double interpolation)
    {
        base.OnDraw(graphics, interpolation);
        frame++;
        if (frame == 1)
        {
            Tap(512, 686);
            if (InCampaign) Key(KeyCode.Escape);
            Require(InManor && SnowflakeCount == 0, "The new player's home must start without snow.");
            Travel(winter:true);
            return;
        }
        if (frame > 900) throw new TimeoutException("Winter did not emit 400 snowflakes.");
        if (SnowflakeCount < 400) return;

        int count = SnowflakeCount;
        int[] snowy = ReadFrame();
        // Re-enter the same winter estate without advancing the simulation.
        // The camera, animation clock, and HUD are identical in the two images.
        if (guest)
        {
            Key(KeyCode.Escape);
            Require(SnowflakeCount == 0, "Guest snow survived the return to the address book.");
            Tap(182, 466);
        }
        else
        {
            Travel(winter:false);
            Require(InManor && SnowflakeCount == 0, "Snow survived the switch to summer.");
            Travel(winter:true);
        }
        Require(SnowflakeCount == 0, "The new winter session retained old particles.");
        base.OnDraw(graphics, interpolation);
        int[] clear = ReadFrame();
        int changed = 0, hudChanges = 0;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x;
                if (snowy[i] == clear[i]) continue;
                if (y is > 100 and < 650) changed++;
                // Both test rectangles lie inside opaque art, clear of transparent sprite borders.
                if (guest ? y is >= 710 and < 721 && x is >= 43 and < 87 :
                    y is >= 103 and < 114 && x is >= 73 and < 191) hudChanges++;
            }
        }
        Require(changed > 100 && hudChanges == 0,
            $"Expected visible snow over the landscape and behind the winter HUD. Map delta {changed}, button delta {hudChanges}.");
        Directory.CreateDirectory(images);
        using var file = File.Create(Path.Combine(images, guest ? "visit-winter-snow.png" : "winter-snow.png"));
        new ImageWriter().WritePng(MemoryMarshal.AsBytes(snowy.AsSpan()).ToArray(),
            Width, Height, ColorComponents.RedGreenBlueAlpha, file);
        Console.WriteLine($"D3D11 {(guest ? "guest" : "estate")} winter snow: {count} live flakes, {changed} changed terrain pixels, {hudChanges} changed button pixels.");
        if (!guest)
        {
            Travel(winter:false);
            Key((KeyCode)'V');
            Tap(585, 512);
            Tap(182, 466);
            guest = true;
            return;
        }
        Completed = true;
        RequestExit();
    }

    private int[] ReadFrame()
    {
        var pixels = new int[Width * Height];
        Render.GraphicsDriver.GetImageData(FrameImage, pixels);
        return pixels;
    }

    private void Tap(float x, float y)
    {
        var s = Render.ScreenScales;
        InputPoint point = new(s.TransX + x * s.ScaleRatioX, s.TransY + y * s.ScaleRatioY);
        Input.Dispatch(InputEvent.Mouse(new(point, InputButtonState.Pressed, InputButtonState.Released, 0)));
        Input.Dispatch(InputEvent.Mouse(new(point, InputButtonState.Released, InputButtonState.Released, 0)));
    }

    private void Travel(bool winter)
    {
        Key((KeyCode)'T');
        Tap(810,43);
        Tap(508,winter ? 523 : 372);
        Require(InManor, "Travel did not enter the selected estate.");
    }

    private void Key(KeyCode key)
    {
        Input.Dispatch(InputEvent.Keyboard(new InputKeyboardState([key])));
        Input.Dispatch(InputEvent.Keyboard(InputKeyboardState.Empty));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
