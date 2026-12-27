using System.Text;
using WindEngine.Diagnostics;
using WindEngine.Graphics.Rendering;
using WindEngine.Input;
using WindEngine.Resources;

internal sealed partial class ManorVerification
{
    internal bool DiagnosticSession { get; init; }

    private bool HoldingPicture(string prefix) => Resources.CaptureResidency("mole").Any(
        r => r.LeaseCount > 0 && r.Type == "wind.image" && r.Id.Name.StartsWith(prefix, StringComparison.Ordinal));

    private IEnumerable<bool> VerifyDiagnostics()
    {
        Console.WriteLine($"Graphics driver: {Render.GraphicsDriver.GetType().Name}");
        var level = Resources.DiagnosticsLevel;
        Require(!Diagnostics.Enabled && Diagnostics.Page == DiagnosticsPage.Hidden, "A player starts without the profiler.");
        Key(KeyCode.F8);
        yield return true;
        yield return true;
        Require(Diagnostics.Page == DiagnosticsPage.Overview && Diagnostics.Count > 0 &&
            Resources.DiagnosticsLevel == ResourceDiagnosticsLevel.Detailed, "F8 starts sampling before entering the village.");
        Key(KeyCode.F9);
        var baseline = Diagnostics.Baseline!;
        Require(Diagnostics.Page == DiagnosticsPage.Resources && baseline != null, "Record the title baseline.");
        EnterWithPrimaryTouch();
        yield return true;
        yield return true;
        var changes = Diagnostics.CaptureSnapshot().CompareTo(baseline!);
        Require(changes.Any(r => r.Id.Package == "mole" && r.LoadedDelta > 0), "Map assets appear in the comparison.");
        Key(KeyCode.F10);
        string CSV(string name) => Encoding.UTF8.GetString(Storage!.UserData.Read($"diagnostics/{name}.csv")!);
        Require(CSV("frames").Contains("draw_calls") && CSV("resources").Contains("mole:"),
            "Exports contain engine samples and resource IDs.");
        long[] input = CSV("input").Split('\n')[1].Split(',').Select(long.Parse).ToArray();
        Require(input.Length == 4 && input[0] >= input[1] && input[1] >= input[2] && input[2] >= 3 && input[3] > 0,
            "The engine reports handled input, focus and captured touches, including canceled presses.");
        Key(KeyCode.F9);
        Require(Diagnostics.Baseline == null, "F9 clears the comparison.");
        for (int i = 0; i < 7 && Diagnostics.Enabled; ++i)
        {
            Key(KeyCode.F8);
            yield return true;
        }
        Require(!Diagnostics.Enabled && Resources.DiagnosticsLevel == level, "Exiting restores the previous diagnostics level.");

        for (int i = 0; i < 5 && (InCampaign || InMainQuestDialog); ++i)
        {
            Key(KeyCode.Escape);
            yield return true;
        }
        Require(InManor, "The store lifetime test starts at the village.");
        bool Bound(string id) => Resources.CaptureResidency("mole").Any(r => r.Id.Name == id && r.LeaseCount > 0);
        bool IsPreloaded(string id) => Resources.CaptureResidency("mole").Any(r => r.Id.Name == id && r.PreloadLeaseCount > 0);
        var point = new InputPoint(Viewport.Transform.LogicalToPixels(946, 711));
        Input.Dispatch(InputEvent.Mouse(new(point, InputButtonState.Pressed, InputButtonState.Released, 0)));
        for (int i = 0; i < 120 && !IsPreloaded("StoreAtlas"); i++) yield return true;
        Require(IsPreloaded("StoreAtlas") && InManor, "The shop prepares its atlas before activation.");
        Resources.SetMemoryPressure(GraphicsMemoryPressure.OverBudget);
        base.OnUpdate(TimeSpan.Zero);
        Require(!Bound("StoreAtlas"), "Pressure cancels speculative loads and releases their leases.");
        Require(Resources.Selection.Quality == "low", "Automatic quality responds to graphics pressure on a live map.");
        Input.Dispatch(new InputEvent { Kind = InputEventKind.CancelMouse });
        Resources.SetMemoryPressure(GraphicsMemoryPressure.Normal);
        Key((KeyCode)'G');
        for (int i = 0; i < 120 && !IsPreloaded("Fishing_fishing"); i++) yield return true;
        Require(IsPreloaded("Fishing_fishing"), "Only the focused game needs its board.");
        Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Require(!Bound("Fishing_fishing") && InManor, "Closing the picker unpins the board.");
        for (int visit = 0; visit < 2; visit++)
        {
            Tap(new(946, 711));
            yield return true;
            Require(Bound("StoreAtlas"), "The shop retains its art while open.");
            Tap(new(928, 376));
            yield return true;
            Require(InFreeShells && Bound("StoreShellAtlas"), "The free page reuses store resources.");
            Key(KeyCode.Escape);
            base.OnUpdate(TimeSpan.Zero);
            Require(InManor && !Bound("StoreAtlas") && !Bound("StoreShellAtlas"), "Page-owned atlases released on return.");
            var events = new InputPoint(Viewport.Transform.LogicalToPixels(250, 115));
            Input.Dispatch(InputEvent.Touch(new(18, events, default, false, InputTouchState.Pressed)));
            for (int i = 0; i < 120 && !IsPreloaded("ActivityForecast"); ++i) yield return true;
            Require(InManor && IsPreloaded("ActivityForecast"), "Prepare the activity poster while its ribbon is held.");
            Input.Dispatch(InputEvent.Touch(new(18, events, events, true, InputTouchState.Released)));
            yield return true;
            Require(InActivityCenter && Bound("ActivityForecast") && !IsPreloaded("ActivityForecast"),
                "The activity owns the poster after the first draw.");
            Key(KeyCode.Escape);
            base.OnUpdate(TimeSpan.Zero);
            Require(InManor && !Bound("ActivityForecast"), "Activity poster released.");
        }
        var friends = new InputPoint(Viewport.Transform.LogicalToPixels(81, 710));
        Input.Dispatch(InputEvent.Mouse(new(friends, InputButtonState.Pressed, InputButtonState.Released, 0)));
        for (int i = 0; i < 120 && !IsPreloaded("FriendsGround0"); ++i) yield return true;
        Require(InManor && IsPreloaded("FriendsGround0"), "The friends sign prepares the first scenery tile.");
        Input.Dispatch(new InputEvent { Kind = InputEventKind.CancelMouse });
        yield return true;
        Require(InManor && !Bound("FriendsGround0"), "Canceling a visit releases the speculative scenery.");
    }
}
