using WindEngine.Input;
using WindEngine.App;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Runtime.InteropServices;
using MoleWorld.Client;
using MoleWorld.Client.Painting;
using MoleWorld.Simulation;
using StbImageWriteSharp;
using WindEngine;
using WindEngine.Resources;

internal sealed class PaintingVerification(AppHostServices services, string images, bool reload) : ManorApp(services)
{
    private IEnumerator<bool>? steps;
    private static readonly Tile PaintHouse = new(94,9);
    internal bool Completed { get; private set; }
    protected override void OnInitialize()
    {
        base.OnInitialize();
        RunWhenInactive = true;
        if (reload)
        {
            const string path = "manor/paintings.bin";
            var data = Storage!.UserData;
            Require(data.Exists(path + ".bak"), "A prior generation of the album is saved.");
            var saved = data.Read(path)!;
            // Publish the same valid album again, then emulate a truncated primary file.
            data.OpenSave<PaintingBook>(path, DecodePaintingBook).Write(saved);
            data.Write(path, saved.AsSpan(0, 7));
            return;
        }
        using var scene = Resources.Get<BinaryResource>(new("mole","Manor_home")).Load();
        var map = ManorScene.Load(scene.Value.Bytes.ToArray()).Map;
        var manor = FarmGame.CreateEstate(map,CurrentTime,[new(PaintHouse,22001,0,0,0)]);
        Storage!.UserData.Write("manor/home.bin",manor.Save());
    }
    protected override void OnDraw(DrawingContext graphics, double interpolation)
    {
        base.OnDraw(graphics,interpolation);
        steps ??= Verify().GetEnumerator();
        if (steps.MoveNext()) return;
        Completed = true;
        RequestExit();
    }

    private IEnumerable<bool> Verify()
    {
        foreach (string name in new[] { "Visitor", "Bowl", "Crate", "Girl" })
        {
            using var plate = Resources.Get<Image>(new("mole", $"Painting{name}")).Load();
            using var reference = Resources.Get<Image>(new("mole", $"Painting{name}Reference")).Load();
            Require(plate.Value is { Width: 652, Height: 480 }, $"{name} plate matches the paper's native pixels");
            var preview = reference.Value;
            Require(preview.Width is > 0 and <= 104 && preview.Height is > 0 and <= 108 &&
                (preview.Width == 104 || preview.Height == 108), $"{name} color reference fills its preview bounds without overflowing");
        }
        Tap(512,686);
        if (InCampaign) Key(KeyCode.Escape);
        Require(InManor, "enter manor");
        if (!reload)
        {
            Tap(314,114);
            Tap(250,318);
            Tap(250,518);
            Tap(576,214);
            Tap(650,580);
            Tap(210,283);
            yield return true;
            Require(Pixel(10,10) == (239 | 228 << 8 | 205 << 16),"minigame menu opens the painting gallery");
            Key(KeyCode.Escape);
            Require(InManor && Storage!.UserData.Read("manor/paintings.bin") == null,
                "the first sheet stays locked until level nine");
            Require(Game.BeginFishing() && Game.CompleteFishing(0,1_000_000) && Game.Level >= 18, "level fixture");
            // Settle the level fixture's earned achievement payouts before measuring painting's zero reward.
            Game.UpdateAchievements(0);
        }
        int xp = Game.Experience, coins = Game.Coins;
        if (reload) Gallery();
        else
        {
            var house = ToScreen(PaintHouse);
            Tap((int)house.X,(int)house.Y);
            Require(!InManor && Game.GetStructureId(PaintHouse) == 22001,
                $"enter 22001 painting house at {house}; resolved {Game.GetStructureId(PaintHouse)}, land {Game.GetLand(PaintHouse)}, production {Game.IsProductionReady(PaintHouse,CurrentTime)}");
        }
        yield return true;
        if (!reload) Capture("painting-gallery");
        Tap(210,283);
        yield return true;
        RequireReference(902,192,new Color(102,187,255),"visitor");
        const int red = 221 | 73 << 8 | 78 << 16, blue = 75 | 158 << 8 | 208 << 16;
        if (!reload)
        {
            Require(Pixel(150,266) == 0xffffff, "blank first sheet");
            Drag((893,186),(902,192),(919,199));
            Require(Book().Sheets[0].Count == 0,"reference image does not accept brush strokes");
            Drag((110,248),(150,266),(195,280));
            Tap(914,277);
            Tap(783,448);
            Touch(InputTouchState.Pressed,125,318);
            Touch(InputTouchState.Moved,158,355);
            Touch(InputTouchState.Released,205,376);
            yield return true;
            Require(Pixel(150,266) == red && Pixel(158,365) == blue, "mouse thin stroke and touch broad stroke");
            Tap(774,396);
            Drag((340,345),(357,351),(370,349),(382,342));
            Tap(841,396);
            Drag((325,495),(341,508),(355,519),(370,525));
            Tap(885,448);
            Drag((362,430),(376,443),(391,451),(408,458));
            Tap(910,75);
            Tap(621,282);
            yield return true;
            RequireReference(930,205,new Color(221,170,34),"bowl");
            Require(Pixel(150,266) == 0xffffff,"independent second sheet");
            Drag((147,250),(150,266),(152,277));
            Tap(910,75);
            Tap(210,505);
            yield return true;
            RequireReference(874,159,new Color(187,136,68),"crate");
            Drag((190,236),(210,257),(227,269));
            Tap(910,75);
            Tap(621,505);
            yield return true;
            RequireReference(912,188,new Color(255,153,170),"girl");
            Drag((236,292),(248,308),(270,325));
            Tap(910,75);
            Tap(210,283);
            yield return true;
            Require(Pixel(150,266) == red,"first sheet preserved while switching paper");
            Capture("painting");
        }
        else
        {
            Require(Pixel(150,266) == red && Pixel(158,365) == blue,"visible strokes after process restart");
            var saved = Book();
            Require(Storage!.UserData.Enumerate("manor").Any(p => p.StartsWith("manor/paintings.bin.corrupt-", StringComparison.Ordinal)),
                "A damaged album is archived while the previous generation is made primary again.");
            Require(saved.Sheets.Select(sheet => sheet.Count).SequenceEqual([5, 1, 1, 1]),
                "all four sheets keep independent strokes after process restart");
            Capture("painting-reload");
            Tap(863,547);
            Require(Book().Sheets[0].Count == 4,"persistent undo");
            Key(KeyCode.Return);
            Input.Dispatch(InputEvent.Keyboard(new InputKeyboardState([KeyCode.Right])));
            base.OnUpdate(TimeSpan.FromSeconds(.2));
            Input.Dispatch(InputEvent.Keyboard(InputKeyboardState.Empty));
            Key(KeyCode.Return);
            Require(Book().Sheets[0].Count == 5 && Book().Sheets[0][^1].Points.Count >= 2, "keyboard can draw and resave");
            Require(Viewport.PixelWidth > Viewport.PixelHeight * 4 / 3 && (float)Viewport.LogicalBounds.X < -44 && PresentedFrameImage.Width > Width,
                "the reopened room has a visible widescreen surround");
            Drag((-44,324),(156,274));
            Require(Book().Sheets[0].Count == 5,"a drag starting in the surround leaves the paper unchanged");
            Drag((156,274),(-44,324),(236,334));
            var clipped = Book().Sheets[0][^1].Points;
            Require(clipped.Count == 2 && clipped[^1].X == 0 && Math.Abs(clipped[^1].Y - 125) <= 1,
                "a diagonal drag clips at the first paper edge and re-entry does not extend it");

            Touch(InputTouchState.Pressed,270,300);
            Touch(InputTouchState.Moved,284,322);
            Require(Book().Sheets[0].Count == 6,"touch is still in progress before the window loses focus");
            // Let the application deliver the real input reset outside the draw callback.
            bool resumed = false;
            Loop.Post(() =>
            {
                SetActive(false);
                SetActive(true);
                resumed = true;
            });
            while (!resumed) yield return true;
            var afterFocusLoss = Book().Sheets[0];
            Require(afterFocusLoss.Count == 7 && afterFocusLoss[^1].Points.Count == 2, "window focus loss saves the active touch stroke");
            Touch(InputTouchState.Released,384,400);
            Require(Book().Sheets[0][^1].Points.SequenceEqual(afterFocusLoss[^1].Points),"late touch release leaves the saved stroke unchanged");
            yield return true;
            Capture("painting-wide", PresentedFrameImage);
        }
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Require(InManor && Game.Experience == xp && Game.Coins == coins,"gallery exit and zero reward");
        Console.WriteLine(reload ? "D3D11 painting: cold reload, undo, keyboard, widescreen edge clipping and focus-loss save passed."
            : "D3D11 painting: menu and manor entrances, locked stage, four colour references, mouse and touch drawing, pen width, palette and independent pages passed.");
    }

    private void Gallery()
    {
        var house = ToScreen(PaintHouse);
        Tap((int)house.X, (int)house.Y);
        Require(!InManor, "open the gallery through its manor building");
    }
    private PaintingBook Book() => PaintingBook.Restore(Storage!.UserData.Read("manor/paintings.bin")!);
    private void Key(KeyCode key)
    {
        Input.Dispatch(InputEvent.Keyboard(new InputKeyboardState([key])));
        Input.Dispatch(InputEvent.Keyboard(InputKeyboardState.Empty));
    }
    private InputPoint Screen(int x,int y) => new(Viewport.Transform.LogicalToPixels(x, y));
    private void Mouse(int x,int y,bool down) => Input.Dispatch(InputEvent.Mouse(new(Screen(x,y),
        down ? InputButtonState.Pressed : InputButtonState.Released,InputButtonState.Released,0)));
    private void Touch(InputTouchState state,int x,int y) => Input.Dispatch(InputEvent.Touch(new(7,Screen(x,y),default,false,state)));
    private void Tap(int x,int y) { Mouse(x,y,true); Mouse(x,y,false); }
    private void Drag(params (int X,int Y)[] path)
    {
        foreach (var p in path) Mouse(p.X,p.Y,true);
        Mouse(path[^1].X,path[^1].Y,false);
    }
    private int[] Pixels(DeviceImage frame)
    {
        var pixels = new int[frame.Width*frame.Height];
        Render.GraphicsDriver.GetImageData(frame,pixels);
        return pixels;
    }
    private int Pixel(int x,int y) => Pixels(FrameImage)[y*Width+x] & 0xffffff;
    private void RequireReference(int x,int y,Color expected,string sheet)
    {
        int actual = Pixel(x,y);
        const int tolerance = 16;
        Require(Math.Abs((actual & 255) - expected.Red) <= tolerance &&
                Math.Abs((actual >> 8 & 255) - expected.Green) <= tolerance &&
                Math.Abs((actual >> 16) - expected.Blue) <= tolerance,
            $"{sheet} colour reference at ({x},{y}), RGB ({actual & 255},{actual >> 8 & 255},{actual >> 16})");
    }
    private void Capture(string name, DeviceImage? frame = null)
    {
        frame ??= FrameImage;
        Directory.CreateDirectory(images);
        using var file = File.Create(Path.Combine(images,name + ".png"));
        new ImageWriter().WritePng(MemoryMarshal.AsBytes(Pixels(frame).AsSpan()).ToArray(),
            frame.Width,frame.Height,ColorComponents.RedGreenBlueAlpha,file);
    }
    private static void Require(bool condition,string step)
    {
        if (!condition) throw new InvalidOperationException("Painting verification failed: " + step);
    }
}
