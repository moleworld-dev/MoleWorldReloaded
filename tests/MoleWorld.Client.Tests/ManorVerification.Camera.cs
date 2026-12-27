using WindEngine.Input;
using System.Runtime.InteropServices;
using MoleWorld.Client;
using MoleWorld.Simulation;
using StbImageSharp;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool ManorCameraSession { get; init; }
    internal bool ManorFocusSession { get; init; }

    private IEnumerable<bool> VerifyManorFocus()
    {
        var bed = new Tile(84, 12);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var estate = FarmGame.CreateEstate(scene.Map, CurrentTime, [new(bed, 1001, 0, 4, 0)]);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(estate, 25);
        estate.ApplyIslandAccountChange(0, 0, 50);
        Storage!.UserData.Write("manor/home.bin", estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor, "Open the home estate with an empty seedbed");
        Vector2 View() => scene.Center(bed) - ToScreen(bed);
        Vector2 originalView = View();
        long before = Game.Revision;
        Tap(new(640, 500));
        base.OnUpdate(TimeSpan.FromMilliseconds(100));
        Require(InManor && View() == originalView && Game.Revision == before, "Tapping unoccupied ground changes neither map nor view");

        Input.Dispatch(InputEvent.Keyboard(new InputKeyboardState([(KeyCode)'A'])));
        base.OnUpdate(TimeSpan.FromMilliseconds(200));
        Input.Dispatch(InputEvent.Keyboard(InputKeyboardState.Empty));
        Require(View().X < originalView.X, "A held movement key pans the viewport west inside the locked area");
        Key((KeyCode)'H');
        Require(View() == originalView && originalView == new Vector2(2518, 0), "H returns to the original map origin");

        void Pad(InputGamePadButtons buttons, InputPoint stick = default)
        {
            ArcadePad!.Set(buttons, stick);
            var duration = TimeSpan.FromMilliseconds(100);
            Input.Poll(duration);
            base.OnUpdate(duration);
        }
        Pad(InputGamePadButtons.None, new(-1, 0));
        Require(View().X < originalView.X, "The polled controller stick pans the same viewport");
        Pad(InputGamePadButtons.None);
        PanManorTo(bed, new(512, 384));
        Require(Vector2.DistanceSquared(ToScreen(bed),new(512,384)) < 1,
            $"Dragging places the crop bed at the viewport focus; map origin {View()}, bed at {ToScreen(bed)}");
        Pad(InputGamePadButtons.A);
        Pad(InputGamePadButtons.None);
        Require(ChoosingSeed, "Controller confirmation opens the focused field with the real field interaction");
        yield return true;
        Capture("focus-controller-field");
        Key(KeyCode.Escape);

        const int flower = 14001;
        var destination = (from x in Enumerable.Range(0, scene.Map.Width)
                           from y in Enumerable.Range(0, scene.Map.Height)
                           let tile = new Tile(x, y)
                           let world = scene.Center(tile)
                           where world.Y is >= 384 and <= 411 && InMapView(ToScreen(tile)) &&
                                 Game.CanPreviewPlacement(null, tile, flower, false, false)
                           orderby Vector2.DistanceSquared(ToScreen(tile), new(512, 398))
                           select tile).First();
        PanManorTo(destination, new(512, 384));
        BuyAtBuildingCounter(flower);
        Require(PreviewTile == destination,
            $"Shop placement begins at the current viewport tile ({destination}, shown {PreviewTile}, selected {Game.SelectedConstructionId}, screen {ToScreen(destination)})");
        int balance = Game.Coins;
        Key(KeyCode.Return);
        Require(Game.GetStructureId(destination) == flower && Game.Coins == balance - 10,
            "Keyboard confirmation places one flower at the visible preview and charges its price");
        Require(PreviewTile is {} next && next != destination && Game.SelectedConstructionId == flower &&
            Game.GetStructureId(next) == 0, "Keyboard confirmation previews another flower without purchasing it");
        yield return true;
        Capture("focus-keyboard-placement");
        Key(KeyCode.Escape);
        Require(!EditingObject && Game.Coins == balance - 10 && Game.GetStructureId(destination) == flower,
            "Canceling the next preview keeps the paid flower and the remaining balance");
        Console.WriteLine("Manor focus passed: empty ground is inert; pointer, keyboard and controller pan; H restores (2518,0); controller opens a field; keyboard places at the preview.");
    }

    private IEnumerable<bool> VerifyManorCamera()
    {
        for (int hz = 30; hz <= 240; hz += 30)
        for (int step = 0; step <= hz / 2; ++step)
        {
            double elapsed = step / (double)hz;
            double t = elapsed < .25 ? elapsed * 4 : 2 - elapsed * 4;
            double expected = t < .5 ? 4 * t * t * t : 1 - 4 * Math.Pow(1 - t, 3);
            Require(ShutterAlpha(elapsed) == (int)Math.Round(255 * expected), "Preserve the half-second flash at each cadence.");
        }
        const string photoKey = "manor/photos/latest.png";
        const string legacyPhoto = "before-album.png";
        const int noFrame = 91000, frameId = 90000;
        Vector2 storeCamera = new(865, 142), cameraBack = new(948, 716), frameButton = new(60, 720);
        Vector2 shutter = new(925, 59), noticeOk = new(520, 462);
        Vector2 resultBack = new(950, 718);
        Vector2 emptyFrame = new(174, 657), firstFrame = new(383, 657), panelClose = new(500, 380);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        Require(Storage!.UserData.Read(photoKey) == null && Storage.UserData.Read("manor/home.bin") == null,
            "the camera scenario requires an unused data directory");
        var estate = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects);
        var experience = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(estate, 25);
        experience.SetValue(estate, 77850);
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        experience.SetValue(estate, 350);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, 300);
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(estate, 0);
        Storage.UserData.Write("manor/home.bin", estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));

        byte[]? Photo() => Storage.UserData.Read(photoKey);
        string album = Path.Combine(runRoot, "userdata", "userdata", "manor", "photos");

        void OpenFarmShelf()
        {
            Tap(new(946, 711));
            Tap(new(96, 376));
            Tap(new(512, 356));
        }

        IEnumerable<bool> SetMembershipByLevel(int xp, int level)
        {
            for (int back = 0; back < 3 && !InManor; back++) { Tap(new(963, 108)); yield return true; }
            Require(InManor && Game.BeginFishing() && Game.CompleteFishing(1, xp - Game.Experience), "bring the existing offline level gate to its next tier");
            for (int frame = 0; frame <= level && (!InManor || frame == 0); frame++) yield return true;
            Require(InManor && Game.Level == level, $"the fixture is level {level} after the normal bonus transition");
            OpenFarmShelf(); yield return true;
            Tap(storeCamera); yield return true;
            Require(InStoreCamera && CameraFrameId == noFrame && !CameraFramesOpen, "each new visit starts as a bare viewfinder");
        }

        IEnumerable<bool> Shoot(Vector2? trigger = null)
        {
            Tap(trigger ?? shutter);
            for (int f = 0; f < 20 && !CameraResultOpen; f++)
            {
                base.OnUpdate(TimeSpan.FromMilliseconds(100));
                yield return true;
            }
            Require(InStoreCamera && CameraResultOpen && !CameraNoticeOpen && Photo() != null,
                "the separate shutter saves a PNG and opens its static photo result");
            yield return true;
        }

        int[] DecodePhoto(byte[] png, string name)
        {
            Require(png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }), "the actual album file has a PNG header");
            var decoded = ImageResult.FromMemory(png, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
            Require(decoded.Width == Width && decoded.Height == Height, $"the actual album file is {Width} by {Height}");
            File.WriteAllBytes(Path.Combine(images, name + ".png"), png);
            return MemoryMarshal.Cast<byte, int>(decoded.Data.AsSpan()).ToArray();
        }

        void CompareViewfinder(int[] view, int[] pixels)
        {
            // Sample the house and nearby tree away from the animated actors and crop flags.
            Rect house = new(731, 172, 122, 110);
            Rect tree = new(587, 104, 75, 31);
            int differences = Changed(view, pixels, house) + Changed(view, pixels, tree);
            int samples = house.Width * house.Height + tree.Width * tree.Height;
            Require(differences < samples * .01, $"the PNG matches the viewfinder's static house and tree, differing pixels {differences}");
            Require(Changed(view, pixels, new Rect(905, 43, 40, 32)) > 500 &&
                Changed(view, pixels, new Rect(0, 665, 120, 103)) > 1200 &&
                Changed(view, pixels, new Rect(884, 665, 140, 103)) > 2000,
                "the shutter, frame and return control footprints are absent from the saved PNG");
            Console.WriteLine($"PNG manor landmarks match screenshot: {samples - differences}/{samples} pixels; all three controls omitted.");
        }

        void CompareResultPreview(int[] result, int[] photo)
        {
            Rect preview = new(276, 189, 471, 353);
            int tested = 0, matching = 0;
            for (int y = 8; y < preview.Height - 8; y += 9)
            for (int x = 8; x < preview.Width - 8; x += 9)
            {
                int sx = (int)((x + .5f) * Width / preview.Width), sy = (int)((y + .5f) * Height / preview.Height);
                if (IsImageColor(result[(preview.Y + y) * Width + preview.X + x], photo[sy * Width + sx], 30)) matching++;
                tested++;
            }
            Require(matching >= tested * .90, $"the original-size result preview displays the saved photo, matching {matching}/{tested} samples");
            Console.WriteLine($"Static result thumbnail matches saved PNG: {matching}/{tested} samples.");
        }

        void CompareFrameRim(int[] frame, int visibleWidth)
        {
            var rim = art.Picture("CameraFrame90000Top");
            int renderedWidth = (int)MathF.Round(rim.Width * 1.05f), left = (Width - renderedWidth) / 2;
            var original = new int[rim.Width * rim.Height];
            Render.GraphicsDriver.GetImageData(rim, original);
            int tested = 0, matching = 0;
            for (int y = 2; y < rim.Height - 2; y += 3)
            for (int x = 2; x < visibleWidth; x += 3)
            {
                int sx = (int)((x - left + .5f) * rim.Width / renderedWidth);
                int source = original[y * rim.Width + sx];
                if ((uint)source >> 24 != 255) continue;
                if (IsImageColor(frame[y * Width + x], source, 20)) matching++;
                tested++;
            }
            Require(tested > 100 && matching >= tested * .80, $"the original widened rim appears in place, matching {matching}/{tested} opaque samples");
            Console.WriteLine($"Original frame rim: {matching}/{tested} opaque samples.");
        }

        void Sweep(Vector2 from, Vector2 to)
        {
            SweepTouch(from, InputTouchState.Pressed);
            SweepTouch(to, InputTouchState.Moved);
            SweepTouch(to, InputTouchState.Released);
        }

        Tap(new(512, 686)); yield return true;
        Require(InManor && Game.Level == 4, "ordinary home manor before opening the store camera");
        int[] manor = Capture("01-manor-before-camera");
        OpenFarmShelf(); yield return true;
        int[] shelf = Capture("02-camera-source-shop-shelf");
        Rect shelfProduct = new(48, 260, 420, 440);
        Tap(storeCamera); yield return true;
        Require(InStoreCamera && Photo() == null && CameraFrameId == noFrame && !CameraFramesOpen,
            "tapping the store camera only opens an unframed viewfinder");
        int[] bare = Capture("03-camera-viewfinder");
        Rect visibleManor = new(170, 205, 660, 365);
        Require(Changed(manor, bare, visibleManor) < 8500, "the viewfinder shows the same manor beneath the normal HUD's footprint");
        var viewfinderOrigin = ManorCameraReference();
        Vector2 panFrom = new(445, 340), panTo = new(620, 340);
        Sweep(panFrom, panTo); yield return true;
        Require(InStoreCamera && Vector2.Distance(ManorCameraReference(), viewfinderOrigin) > 100 &&
            Changed(bare, ReadFrame(), new Rect(170, 130, 660, 495)) > 15000, "dragging moves the viewfinder and changes the rendered scene");
        Sweep(panTo, panFrom); yield return true;
        Tap(cameraBack); yield return true;
        Require(!InStoreCamera && !InManor && Photo() == null && Changed(shelf, Capture("04-camera-immediate-return"), shelfProduct) < 500,
            "back returns immediately to the very same shop shelf without writing a photo");

        Tap(storeCamera); yield return true;
        int beans = Game.Coins, shells = Game.BonusCurrency;
        Tap(frameButton); yield return true;
        Require(InStoreCamera && CameraNoticeOpen && !CameraFramesOpen && CameraFrameId == noFrame && Photo() == null,
            "the ordinary profile can use the camera but receives the frame-membership notice");
        Capture("05-camera-ordinary-frame-notice");
        Tap(noticeOk); yield return true;
        Require(InStoreCamera && !CameraNoticeOpen && !CameraFramesOpen, "the membership notice returns to the bare viewfinder");
        using var oldPng = new MemoryStream();
        new StbImageWriteSharp.ImageWriter().WritePng([212, 158, 48, 255, 20, 145, 90, 255], 2, 1,
            StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, oldPng);
        byte[] oldBytes = oldPng.ToArray();
        Storage.UserData.Write(photoKey, oldBytes);
        int[] plainView = ReadFrame();
        foreach (bool step in Shoot()) yield return step;
        int[] plainResult = Capture("06-camera-plain-photo-receipt");
        byte[] plainBytes = Photo()!;
        Require(Storage.UserData.Read("manor/photos/" + legacyPhoto) is {} migrated && migrated.SequenceEqual(oldBytes),
            "the first shutter preserves the existing legacy latest.png byte for byte before replacing it");
        Console.WriteLine("Legacy latest.png migrated byte for byte.");
        int[] plain = DecodePhoto(plainBytes, "07-camera-plain-saved");
        CompareViewfinder(plainView, plain);
        CompareResultPreview(plainResult, plain);
        Require(Game.Coins == beans && Game.BonusCurrency == shells, "taking an ordinary photo charges neither currency");
        Key(KeyCode.Right);
        Key(KeyCode.Return);
        Require(CameraResultOpen, "keyboard focus can activate a share action without closing the result");
        Key(KeyCode.Escape);
        Require(CameraResultOpen, "keyboard dismisses the share notice and returns to the result");
        Key(KeyCode.Left);
        Key(KeyCode.Return);
        yield return true;
        Require(InStoreCamera && !CameraResultOpen && CameraFrameId == noFrame, "closing the photo result returns to a bare viewfinder");
        Tap(cameraBack); yield return true;

        foreach (bool step in SetMembershipByLevel(950, 5)) yield return step;
        Tap(frameButton); yield return true;
        Require(CameraFramesOpen && !CameraNoticeOpen, "level five opens the member frame shelf");
        Capture("08-camera-member-frame-shelf");
        Tap(firstFrame); yield return true;
        Require(CameraNoticeOpen && CameraFramesOpen && CameraFrameId == noFrame,
            "a first-tier member may preview choices but cannot select a tier-three frame");
        Capture("09-camera-locked-frame");
        Tap(noticeOk); yield return true;
        Tap(panelClose); yield return true;
        Require(InStoreCamera && !CameraFramesOpen && !CameraNoticeOpen, "closing frame options leaves the viewfinder unframed");
        Tap(cameraBack); yield return true;

        foreach (bool step in SetMembershipByLevel(77850, 15)) yield return step;
        beans = Game.Coins; shells = Game.BonusCurrency;
        Tap(frameButton); yield return true;
        Tap(firstFrame); yield return true;
        Require(InStoreCamera && CameraFramesOpen && !CameraNoticeOpen && CameraFrameId == frameId,
            "the third tier previews its first unlocked original frame without buying it");
        Tap(emptyFrame); yield return true;
        Require(CameraFramesOpen && CameraFrameId == noFrame, "the first cell clears a chosen frame without closing the shelf");
        Tap(firstFrame); yield return true;
        Tap(panelClose); yield return true;
        Require(!CameraFramesOpen && CameraFrameId == frameId && Photo()!.SequenceEqual(plainBytes),
            "closing the frame options applies the preview without writing a photo");
        int[] framedView = Capture("10-camera-framed-viewfinder");
        CompareFrameRim(framedView, 840);
        foreach (bool step in Shoot()) yield return step;
        byte[] framedBytes = Photo()!;
        Require(!framedBytes.SequenceEqual(plainBytes), "the framed shutter creates a new image");
        int[] framed = DecodePhoto(framedBytes, "11-camera-framed-saved");
        CompareFrameRim(framed, Width);
        CompareViewfinder(framedView, framed);
        CompareResultPreview(Capture("11a-camera-framed-result"), framed);
        Require(Game.Coins == beans && Game.BonusCurrency == shells && Game.OwnedCount(frameId) == 0,
            "using an unlocked frame needs no purchase or installed object");
        Tap(resultBack); yield return true;
        Require(InStoreCamera && CameraFrameId == noFrame && !CameraResultOpen, "photo result clears the selected frame");
        int[] secondBareView = ReadFrame();
        foreach (bool step in Shoot()) yield return step;
        byte[] secondBare = Photo()!;
        CompareViewfinder(secondBareView, DecodePhoto(secondBare, "11b-camera-unframed-again"));
        byte[][] archived = Directory.EnumerateFiles(album, "*.png").Where(path => Path.GetFileName(path) is not ("latest.png" or legacyPhoto))
            .Select(File.ReadAllBytes).ToArray();
        Require(archived.Length == 3 && archived.Any(png => png.SequenceEqual(plainBytes)) &&
            archived.Any(png => png.SequenceEqual(framedBytes)) && archived.Any(png => png.SequenceEqual(secondBare)),
            "each shutter keeps its own archived PNG when the latest photo is replaced");
        Console.WriteLine($"Album keeps {archived.Length} archived PNGs as well as latest.png.");
        Tap(resultBack); yield return true;
        Tap(frameButton); yield return true;
        Tap(firstFrame); yield return true;
        Tap(panelClose); yield return true;
        Tap(cameraBack); yield return true;
        Require(!InStoreCamera && !InManor && Photo()!.SequenceEqual(secondBare) && Directory.EnumerateFiles(album, "*.png").Count() == 5 &&
            Changed(shelf, Capture("12-camera-cancel-returns-to-shop"), shelfProduct) < 500,
            "leaving a newly framed preview before shooting retains the last photo and the original store shelf");

        const int wideWidth = 1100, wideHeight = 600;
        Loop.Post(() => ResizeHudWindow!(wideWidth, wideHeight));
        for (int f = 0; f < 90 && Viewport.PixelWidth != wideWidth; f++) yield return true;
        Require(Viewport.PixelWidth == wideWidth && Viewport.PixelHeight == wideHeight && Viewport.Transform.OffsetX > 0, "the camera fixture reaches a wide window");
        yield return true;
        float leftWing = (float)Viewport.LogicalBounds.X, rightWing = Viewport.Transform.PixelsToLogical(Viewport.PixelWidth, 0).X - Width;
        Tap(storeCamera + new Vector2(rightWing, 0)); yield return true;
        Require(InStoreCamera && PresentedFrameImage.Width > Width, "the store opens a wide viewfinder");
        Tap(frameButton + new Vector2(leftWing, 0)); yield return true;
        Require(CameraFramesOpen, "the frame shelf button is interactive in the left wing");
        Tap(panelClose); yield return true;
        Tap(shutter);
        for (int f = 0; f < 6; f++) { base.OnUpdate(TimeSpan.FromMilliseconds(100)); yield return true; }
        Require(!CameraResultOpen && Photo()!.SequenceEqual(secondBare), "the old shutter location is inactive in a wide viewfinder");
        int stride = PresentedFrameImage.Width, left = -(int)MathF.Floor(leftWing);
        int[] wideView = Capture("13-camera-wide-viewfinder", presented: true);
        int[] center = new int[Width * Height];
        for (int y = 0; y < Height; y++) wideView.AsSpan(y * stride + left, Width).CopyTo(center.AsSpan(y * Width, Width));
        foreach (bool step in Shoot(shutter + new Vector2(rightWing, 0))) yield return step;
        int[] widePhoto = DecodePhoto(Photo()!, "14-camera-wide-center-photo");
        // The shutter advances the river, workers, and flags. Use the static house and tree for alignment.
        int moved = Changed(center, widePhoto, new Rect(520, 183, 140, 115)) +
            Changed(center, widePhoto, new Rect(395, 49, 68, 76));
        Require(moved < 200, $"the wide viewfinder archives the centered 1024 × 768 view (landmark differences: {moved})");
        Capture("15-camera-wide-result", presented: true);
        Tap(resultBack); yield return true;
        Tap(cameraBack + new Vector2(rightWing, 0)); yield return true;
        Require(!InStoreCamera && !InManor, "the right wing camera back button returns to the store");
        Console.WriteLine($"Wide camera passed at {Viewport.PixelWidth} × {Viewport.PixelHeight}: edge controls and a centered 1024 × 768 PNG ({moved} static landmark differences).");
    }
}
