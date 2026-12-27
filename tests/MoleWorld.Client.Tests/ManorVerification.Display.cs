using MoleWorld.Client;
using WindEngine.App;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyDisplay(bool reload)
    {
        Tap(new(985, 724));
        Tap(new(905, 596));
        Tap(new(510, 183));
        yield return true;
        if (reload)
        {
            Require(DisplaySettings == new DisplayOptions(DisplayRate.Fps30, true, BackgroundQuality.Low) &&
                Resources.Selection.Quality == "low" &&
                Presentation.Requested.Rate == RenderRate.Cap(30) &&
                Presentation.Requested.Background == BackgroundPolicy.Limit(15),
                "A fresh host should load the request, not the last device's negotiated rate.");
            Capture("display-reloaded", 64);
            Tap(new(201, 261)); Tap(new(243, 401)); Tap(new(215, 530));
            Require(DisplaySettings == new DisplayOptions() && Presentation.Requested.Background == BackgroundPolicy.Pause,
                "Default restores host pacing and background pause.");
            Key(KeyCode.Escape);
            Key(KeyCode.Escape);
            Key(KeyCode.Escape);
            Require(Game == null, "Back navigation leaves the game on the title screen.");
            yield break;
        }

        Require(DisplaySettings == new DisplayOptions(), "First launch follows host defaults.");
        Capture("display-default", 64);
        Require(DisplayOptions.Decode(new byte[] { 1, 1, 1 }) == new DisplayOptions(DisplayRate.Fps30, true) &&
            DisplayOptions.Decode(new byte[] { 2, 1, 1, 4 }) == null, "Preserve previous pacing and reject unknown quality settings.");
        using var tile = Resources.Get<Image>(new("mole", "Scenery_bg_0_0")).Bind();
        Tap(new(687, 530));
        Resources.SetMemoryPressure(GraphicsMemoryPressure.High);
        base.OnUpdate(TimeSpan.Zero);
        Require(Resources.Selection.Quality == "original" && tile.Value.PixelWidth == 1024,
            "Manual quality remains authoritative.");
        Tap(new(215, 530));
        Resources.SetMemoryPressure(GraphicsMemoryPressure.Normal);
        base.OnUpdate(TimeSpan.Zero);
        Require(DisplaySettings.Quality == BackgroundQuality.Auto && Resources.Selection.Quality == "low" &&
            tile.Value.Width == 1024 && tile.Value.PixelWidth == 512, "Pressure latches the smaller background, preserving coordinates.");
        yield return true;
        Capture("display-low-memory", 64);
        Tap(new(215, 530));
        Require(Resources.Selection.Quality == null && tile.Value.PixelWidth == 1024, "Auto can recover without restarting.");
        void Mouse(int x, int y, InputButtonState state) => Input.Dispatch(InputEvent.Mouse(new(
            new InputPoint(Viewport.Transform.LogicalToPixels(x, y)), state, InputButtonState.Released, 0)));
        void Touch(int x, int y, InputTouchState state) => Input.Dispatch(InputEvent.Touch(new(47,
            new InputPoint(Viewport.Transform.LogicalToPixels(x, y)), default, false, state)));
        Tap(new(291, 240));
        Mouse(361, 261, InputButtonState.Pressed);
        Mouse(291, 240, InputButtonState.Released);
        Touch(361, 261, InputTouchState.Pressed);
        Touch(291, 240, InputTouchState.Released);
        Require(DisplaySettings == new DisplayOptions(), "A transparent corner cannot start or complete a selection.");
        Tap(new(946, 11));
        Touch(978, 44, InputTouchState.Pressed);
        Touch(946, 11, InputTouchState.Released);
        yield return true; // The close button's transparent corner must leave the following controls available.
        var rates = new[] { RenderRate.Cap(30), RenderRate.Cap(60), RenderRate.Cap(120), RenderRate.FollowDisplay };
        for (int i = 0; i < rates.Length; ++i)
        {
            Tap(new(361 + 150 * i, 261));
            long revision = Presentation.Status.Revision;
            yield return true;
            yield return true;
            Require(Presentation.Requested.Rate == rates[i] && Presentation.Status.ProcessedRevision >= revision,
                $"The host must negotiate {rates[i]} at the next frame boundary.");
        }
        Capture("display-follow", 64);
        Tap(new(361, 261)); Tap(new(482, 400)); Tap(new(459, 530));
        yield return true;
        yield return true;
        var before = Presentation.Statistics;
        for (int i = 0; i < 24; ++i) yield return true;
        var after = Presentation.Statistics;
        Require(after.Draws - before.Draws == 24 && after.Updates - before.Updates >= 36,
            $"30 fps must not halve fixed updates ({after.Updates - before.Updates} in {after.Draws - before.Draws} draws).");
        Require(DisplaySettings == new DisplayOptions(DisplayRate.Fps30, true, BackgroundQuality.Low) &&
            tile.Value.PixelWidth == 512, "The controls are independent.");
        Console.WriteLine($"30 FPS test: {after.Draws - before.Draws} draws, {after.Updates - before.Updates} fixed updates.");
    }
}
