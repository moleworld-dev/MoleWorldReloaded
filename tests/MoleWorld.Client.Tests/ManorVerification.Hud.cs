using WindEngine.Input;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal Action<int, int>? ResizeHudWindow { get; init; }
    internal bool HomeHudSession { get; init; }

    private void OpenGamesFromService()
    {
        Tap(new(314, 114)); Tap(new(250, 318)); Tap(new(250, 518));
    }

    private void OpenTravelFromService()
    {
        Tap(new(314, 114)); Tap(new(250, 318)); Tap(new(250, 318));
    }

    private IEnumerable<bool> VerifyHomeHud()
    {
        base.OnUpdate(TimeSpan.Zero);
        if (InMainQuestDialog) Key(KeyCode.Escape);
        yield return true;
        Require(InManor, "the initial quest prompt can close before exercising the HUD");
        var expanded = Capture("manor-hud");
        void TouchAt(int x, int y, InputTouchState state)
        {
            InputPoint pixel = new(Viewport.Transform.LogicalToPixels(x, y));
            Input.Dispatch(InputEvent.Touch(new(3, pixel, default, false, state)));
        }
        void Touch(int x, int y)
        {
            TouchAt(x, y, InputTouchState.Pressed);
            TouchAt(x, y, InputTouchState.Released);
        }
        // Verify both pointer paths at the IDA-derived primary controls.
        Touch(81, 710);
        Require(!InManor, "original friends sign opens local visits");
        Key(KeyCode.Escape);
        Tap(new(946, 711));
        Require(!InManor, "original building sign opens the building shelf");
        yield return true; Capture("hud-building-shelf");
        Key(KeyCode.Escape);
        Touch(96, 169);
        Require(!InManor, "resident count plaque opens the local roster");
        Key(KeyCode.Escape);
        Tap(new(314, 114)); Require(!InManor, "service ribbon opens the original four-card surface");
        yield return true; Capture("hud-service"); Key(KeyCode.Escape);
        Touch(250, 115); Require(!InManor, "event ribbon opens local activities"); Key(KeyCode.Escape);
        Tap(new(204, 162)); Require(!InManor, "native letter opens the story journal"); Key(KeyCode.Escape);
        int wallet = Game.BonusCurrency;
        Touch(946, 632);
        Require(InFreeShells && Game.BonusCurrency == wallet, "The free sign opens the grant page without a daily task.");
        Key(KeyCode.Escape);
        var original = ManorCameraReference();
        Touch(117, 16);
        yield return true; var folded = Capture("hud-folded");
        Require(Changed(expanded, folded, new(65, 36, 110, 105)) > 2300, "the plaque actually leaves the framebuffer");
        Touch(117, 34);
        yield return true;
        Require(InManor && ManorCameraReference() == original,
            $"ground below the folded tab is inert (in manor {InManor}, camera {original} -> {ManorCameraReference()})");
        Touch(117, 16); Touch(205, 160);
        Require(!InManor, "reopened profile plaque restores the letter hit target"); Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.FromSeconds(22));
        yield return true; Capture("hud-idle");
        Touch(431, 410);
        base.OnUpdate(TimeSpan.FromSeconds(.31));
        Touch(81, 710); Require(!InManor, "village input restores idle signs"); Key(KeyCode.Escape);
        if (ResizeHudWindow is {} resize)
        {
            int oldWidth = Viewport.PixelWidth, oldHeight = Viewport.PixelHeight;
            Loop.Post(() => resize(1100, 600));
            for (int i = 0; i < 90 && Viewport.Transform.OffsetX == 0; i++) yield return true;
            yield return true;
            int left = Viewport.EnclosingLogicalBounds.X;
            int right = Viewport.EnclosingLogicalBounds.X + Viewport.EnclosingLogicalBounds.Width;
            int width = PresentedFrameImage.Width;
            Require(left < -81 && right > Width + 78 && width == right - left,
                "the manor presents both side strips beyond the classic reference canvas");
            var widescreen = Capture("hud-widescreen", presented: true);
            int SideColors(int x) => Enumerable.Range(200, 350).SelectMany(y =>
                Enumerable.Range(x, 30).Select(column => widescreen[y * width + column])).Distinct().Take(64).Count();
            Require(SideColors(20) == 64 && SideColors(width - 50) == 64, "both side strips contain terrain");
            Touch(left + 96, 169);
            yield return true;
            Require(!InManor && PresentedFrameImage.Width == width, "the resident roster keeps the wide manor background");
            var roster = Capture("resident-roster-widescreen", presented: true);
            static int Green(int color) => (color >> 8) & 255;
            int edge = 350 * width + 15;
            Require(Green(roster[edge]) < Green(widescreen[edge]) / 2, "the resident roster shades terrain up to the window edge");
            Tap(new(990, 34));
            Require(InManor, "the resident roster closes at its original centered button position");
            var beforeDrag = ManorCameraReference();
            TouchAt(left + 81, 710, InputTouchState.Pressed);
            TouchAt(300, 500, InputTouchState.Moved);
            TouchAt(300, 500, InputTouchState.Released);
            Require(InManor && ManorCameraReference() == beforeDrag, "dragging off the native sign cancels without panning");
            Touch(left + 81, 710); Require(!InManor, "touch reaches the friends sign at the actual left edge");
            Key(KeyCode.Escape);
            Touch(right - 78, 632);
            yield return true;
            Require(InFreeShells, "The wide free sign stays above the build sign.");
            Capture("hud-free-shells-wide", presented: true);
            Touch(right - (right - left - 1200) / 2 - 150, 594);
            Require(Game.BonusCurrency == wallet + 3500, "The rightmost free button uses the wide viewport.");
            Touch(right - 66, 100);
            Require(InManor, "Wide free page back button returns to the manor.");
            Tap(new(right - 78, 711)); Require(!InManor, "mouse reaches the building sign at the actual right edge");
            Key(KeyCode.Escape);
            Loop.Post(() => resize(oldWidth, oldHeight));
            for (int i = 0; i < 90 && Viewport.PixelWidth != oldWidth; i++) yield return true;
        }
        Console.WriteLine("D3D11 manor HUD: original folding plaque, ribbons, signs, 21-second idle reveal, service page and widescreen touch passed.");
    }
}
