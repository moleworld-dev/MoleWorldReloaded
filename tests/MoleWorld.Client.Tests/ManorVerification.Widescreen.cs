using MoleWorld.Windows;
using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Reflection;
using System.Runtime.InteropServices;
using MoleWorld.Client;
using StbImageWriteSharp;
using WindEngine;
using WindEngine.Platforms.Windows;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private const int ClassicWindowWidth = 800, WideWindowWidth = 1248, TestWindowHeight = 600;
    private nint WidescreenWindow { get; init; }

    internal static int RunWidescreen(string root, string screenshots)
    {
        Directory.CreateDirectory(screenshots);
        using var host = new WindowsHost(WindowsGraphics.Configure(
            new WindowOptions("摩尔庄园 · 宽屏验证", Path.Combine(root, "userdata")) { Width = Width, Height = Height },
            Environment.GetEnvironmentVariable("MOLEWORLD_TEST_GRAPHICS") ?? "d3d11"));

        host.SetPreferredWindowSize(ClassicWindowWidth, TestWindowHeight);
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, root, screenshots, false)
        {
            WidescreenWindow = host.WindowHandle,
            ResizeHudWindow = host.SetPreferredWindowSize
        });
        return tested?.Completed == true ? 0 : 1;
    }

    private IEnumerable<bool> VerifyWidescreen()
    {
        Require(Viewport.PixelWidth == ClassicWindowWidth && Viewport.PixelHeight == TestWindowHeight && Viewport.Transform.OffsetX == 0,
            $"the window starts at 4:3, got {Viewport.PixelWidth} × {Viewport.PixelHeight}");
        yield return true;
        var classicTitle = CaptureWidescreenClient("01-title-4x3");
        CheckStretchedBackdrop(classicTitle, "TitleScreen");
        foreach (bool frame in ResizeWidescreenClient(WideWindowWidth)) yield return frame;
        int designX = (int)Viewport.Transform.OffsetX;
        Require(designX == (WideWindowWidth - ClassicWindowWidth) / 2,
            "the original 4:3 design is centered inside the wide client");
        var cleanWideTitle = CaptureWidescreenClient("02-title-2.08x1-baseline");
        foreach (bool frame in ResizeWidescreenClient(ClassicWindowWidth)) yield return frame;

        // The VIP tutorial has its own verification. Start here with the normal members panel.
        Storage!.UserData.Write("manor/vip-tutorial.bin", [1]);
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        if (InMainQuestDialog) Key(KeyCode.Escape);
        yield return true;
        yield return true;
        Require(InManor, "enter the 4:3 manor");
        var classicHud = CaptureWidescreenClient("03-manor-4x3");
        var club = new Vector2(256, 50);
        Tap(club);
        Require(InVip && VipTutorialPage == 0, "the classic VIP ribbon opens the members panel");
        Tap(new(778, 236));
        Require(InManor, "the classic VIP close returns to the manor");

        foreach (bool frame in ResizeWidescreenClient(WideWindowWidth)) yield return frame;
        float left = (float)Viewport.LogicalBounds.X;
        float right = Viewport.Transform.PixelsToLogical(Viewport.PixelWidth, 0).X;
        var wideHud = CaptureWidescreenClient("04-manor-2.08x1");

        // The artwork stays at the edge. A few blended pixels change with the terrain under its rim.
        Rect clubPatch = new(184, 30, 30, 26);
        Require(wideHud.Similarity(classicHud, clubPatch, 0, tolerance: 20) > .80,
            "the VIP ribbon is drawn at its original distance from the window edge");
        Require(wideHud.Similarity(classicHud, clubPatch, designX, tolerance: 20) < .25,
            "the old VIP position has no second ribbon");

        Vector2 leftSign = new(left + 81, 710), rightSign = new(right - 78, 711);
        VipTouch(leftSign);
        Require(!InManor && !InVip, "the actual left wing hits the friends sign on the map");
        Key(KeyCode.Escape);
        Tap(rightSign);
        Require(!InManor && !InVip, "the actual right wing hits the build sign on the map");
        Key(KeyCode.Escape);
        Require(InManor, "both wing controls closed back to the manor");

        Tap(club);
        Require(InManor, "the old VIP button position does not activate the members panel");
        VipTouch(new(left + club.X, club.Y));
        Require(InVip && VipTutorialPage == 0, "the shifted VIP ribbon opens the members panel by touch");
        yield return true;
        yield return true;
        CaptureWidescreenClient("05-vip-2.08x1");
        var camera = ManorCameraReference();
        VipTouch(leftSign);
        Tap(rightSign);
        Require(InVip && !InVipDialog && !InVipDetails && ManorCameraReference() == camera,
            "the VIP panel blocks touch and mouse on the map controls in both wings");
        Tap(new(778, 236));
        Require(InManor, "the wide VIP panel closes at its centered button");

        yield return true;
        yield return true;
        var beforeRoster = ReadWidescreenClient();
        Tap(new(left + 96, 169));
        Require(!InManor, "the edge-anchored resident count opens the workbook");
        yield return true;
        yield return true;
        var roster = CaptureWidescreenClient("06-resident-workbook-2.08x1");
        Require(PresentedFrameImage.Width > Width, "the workbook uses a full-width manor backdrop");
        foreach (int x in new[] { 1, 20, roster.Width - 21, roster.Width - 2 })
        {
            int shaded = Enumerable.Range(180, 290).Count(y =>
                roster.Brightness(x, y) * 2 < beforeRoster.Brightness(x, y));
            Require(shaded > 250, $"the workbook darkens the underlying terrain at client x={x} (dark pixels: {shaded})");
        }
        VipTouch(leftSign);
        Tap(rightSign);
        Require(!InManor && ManorCameraReference() == camera, "workbook wings do not activate the covered manor");
        Tap(new(990, 34));
        Require(InManor, "the workbook still closes at its original centered control");

        Key((KeyCode)'T');
        yield return true;
        yield return true;
        var shore = CaptureWidescreenClient("09-west-shore-2.08x1");
        int sea = Enumerable.Range(130, 280).Count(y => Math.Abs(shore.Brightness(10, y) - (83 + 175 + 203)) <= 3);
        Require(sea > 260 && shore.Width == WideWindowWidth, "the western travel shortcut extends the open sea to the left window edge");
        Key(KeyCode.Escape);
        Require(InManor && ManorCameraReference() == camera, "leaving the western shore restores the same manor camera");
        yield return true;
        yield return true;
        Key(KeyCode.Escape);
        yield return true;
        yield return true;
        var wideTitle = CaptureWidescreenClient("07-title-from-manor-2.08x1");
        CheckStretchedBackdrop(wideTitle, "TitleScreen");
        CheckTitleWings(wideTitle);
        yield return true;
        CheckTitleWings(ReadWidescreenClient());
        Tap(new(right - 40, 724));
        Tap(new(right - 37, 570));
        yield return true;
        MatchScreenArt(Capture("08-help-opened-from-right-wing"), "TitleHelpHeading", 447, 29, 9);
        Console.WriteLine($"Windows {Render.GraphicsDriver.GetType().Name} client passed: 800 × 600 to 1248 × 600 in one window; VIP and workbook overlays, western shore, full-width iPad title art, and edge-anchored help.");

        void CheckTitleWings(ClientFrame title)
        {
            int rightWing = designX + ClassicWindowWidth;
            Require(title.Similarity(cleanWideTitle, new(0, 0, designX, title.Height), 0) > .995 &&
                    title.Similarity(cleanWideTitle, new(rightWing, 0, title.Width - rightWing, title.Height), 0) > .995,
                "both title wings match the clean baseline after switching directly from the wide manor");
        }
    }

    private void CheckStretchedBackdrop(ClientFrame frame, string imageId)
    {
        using var poster = Resources.Get<Image>(new("mole", imageId)).Load();
        int w = poster.Value.Width, h = poster.Value.Height;
        var source = new int[w * h];
        Render.GraphicsDriver.GetImageData(poster.Value, source);
        double sx = (double)frame.Width / w, sy = (double)frame.Height / h;
        // Check both outer strips independently so one exposed map edge cannot pass on the center alone.
        foreach (var (start, end) in new[] { (16, w / 8), (w / 8, 7 * w / 8), (7 * w / 8, w - 16) })
        {
            int matched = 0, checkedPixels = 0;
            for (int y = 24; y < h * 2 / 3; y += 7)
            for (int x = start; x < end; x += 7)
            {
                int expected = source[y * w + x];
                int actual = frame.Pixels[(int)((y + .5) * sy) * frame.Width + (int)((x + .5) * sx)];
                bool same = true;
                for (int shift = 0; shift < 24; shift += 8)
                    same &= Math.Abs((expected >> shift & 255) - (actual >> shift & 255)) <= 20;
                if (same) matched++;
                checkedPixels++;
            }
            Require(matched > checkedPixels * .8, $"{imageId} at x={start}..{end}: {matched}/{checkedPixels} pixels match");
        }
    }

    private IEnumerable<bool> ResizeWidescreenClient(int width)
    {
        Loop.Post(() => ResizeHudWindow!(width, TestWindowHeight));
        for (int i = 0; i < 90 && Viewport.PixelWidth != width; i++) yield return true;
        Require(Viewport.PixelWidth == width && Viewport.PixelHeight == TestWindowHeight,
            $"the same window resizes to {width} × {TestWindowHeight}, got {Viewport.PixelWidth} × {Viewport.PixelHeight}");
        yield return true;
        yield return true;
    }

    private ClientFrame CaptureWidescreenClient(string name)
    {
        var frame = ReadWidescreenClient();
        using var file = File.Create(Path.Combine(images, name + ".png"));
        new ImageWriter().WritePng(MemoryMarshal.AsBytes(frame.Pixels.AsSpan()).ToArray(),
            frame.Width, frame.Height, ColorComponents.RedGreenBlueAlpha, file);
        return frame;
    }

    private bool ReadSwapChain => Render.GraphicsDriver.GetType().Name == "D3D11GraphicsDriver";

    private void EnableWideFrameCapture()
    {
        if (ResizeHudWindow == null || ReadSwapChain) return;
        // Only the D3D11 baseline exposes the borrowed swap-chain texture used below.
        // Ask WindEngine for its own final, pixel-sized surface on other renderers. This switch
        // is internal in preview.7, so keep the adapter entirely inside the verification host.
        var retain = typeof(RenderContext).GetProperty("RetainAppFrame", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new NotSupportedException("WindEngine does not expose the retained app frame.");
        retain.SetValue(Render, true);
        Console.WriteLine($"Composed frame capture: {Render.GraphicsDriver.GetType().Name}.");
    }

    private ClientFrame ReadWidescreenClient()
    {
        var driver = Render.GraphicsDriver;
        if (!ReadSwapChain)
        {
            // A preceding pixel check may have bound a small reference image. Select the
            // logical screen so that the engine resolves it back to the retained frame.
            Render.RenderDevice.BindTargets(RenderTargetBinding.Screen);
            var frame = Render.RenderDevice.CurrentTargets.Image
                ?? throw new InvalidOperationException($"No composed window target on {driver.GetType().Name}.");
            Require(frame.PixelWidth == Viewport.PixelWidth && frame.PixelHeight == Viewport.PixelHeight,
                $"Expected the composed {Viewport.PixelWidth} × {Viewport.PixelHeight} frame, got {frame.PixelWidth} × {frame.PixelHeight}.");
            var result = new int[frame.PixelWidth * frame.PixelHeight];
            driver.GetImageData(frame, result);
            return CheckFrame(result);
        }
        var type = driver.GetType();
        const BindingFlags instanceMember = BindingFlags.Instance | BindingFlags.NonPublic;
        // Read the exact D3D11 swap-chain frame before Present, including the final scale and offsets.
        // WindEngine's pinned driver has no public swap-chain readback. The borrowed texture stays owned by the driver.
        var backBuffer = type.GetField("backBuffer", instanceMember)!.GetValue(driver)!;
        var textureType = type.GetNestedType("D3D11Texture", BindingFlags.NonPublic)!;
        var constructor = textureType.GetConstructors().Single();
        var format = Enum.Parse(constructor.GetParameters()[7].ParameterType, "FormatB8G8R8A8Unorm");
        var texture = constructor.Invoke([driver, backBuffer, null, null, Viewport.PixelWidth, Viewport.PixelHeight, true, format, false]);
        var read = type.GetMethod("ReadTextureRgba", instanceMember)!;
        var rgba = (byte[])read.Invoke(driver, [texture])!;
        return CheckFrame(MemoryMarshal.Cast<byte, int>(rgba).ToArray());
    }

    private ClientFrame CheckFrame(int[] pixels)
    {
        for (int i = 0; i < pixels.Length; i++) pixels[i] |= unchecked((int)0xff000000);
        Require(pixels.Length == Viewport.PixelWidth * Viewport.PixelHeight && pixels.Distinct().Take(512).Count() == 512,
            "the composed frame is populated at the window client dimensions");
        return new(Viewport.PixelWidth, Viewport.PixelHeight, pixels);
    }

    private sealed record ClientFrame(int Width, int Height, int[] Pixels)
    {
        internal double Similarity(ClientFrame source, Rect area, int offset, int tolerance = 0)
        {
            int match = 0, total = 0;
            for (int y = area.Y; y < area.Y + area.Height; y += 2)
            for (int x = area.X; x < area.X + area.Width; x += 2)
            {
                int actual = Pixels[y * Width + x + offset], expected = source.Pixels[y * source.Width + x];
                if (Math.Abs((actual & 255) - (expected & 255)) <= tolerance &&
                    Math.Abs((actual >> 8 & 255) - (expected >> 8 & 255)) <= tolerance &&
                    Math.Abs((actual >> 16 & 255) - (expected >> 16 & 255)) <= tolerance) match++;
                total++;
            }
            return (double)match / total;
        }

        internal int Brightness(int x, int y)
        {
            int pixel = Pixels[y * Width + x];
            return (pixel & 255) + (pixel >> 8 & 255) + (pixel >> 16 & 255);
        }
    }
}
