using System.Text;
using WindEngine.Diagnostics;
using WindEngine.Input;
using WindEngine.Resources;

internal sealed partial class ManorVerification
{
    internal bool DiagnosticSession { get; init; }

    private IEnumerable<bool> VerifyDiagnostics()
    {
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
        Tap(new(512, 686));
        yield return true;
        yield return true;
        var changes = Diagnostics.CaptureSnapshot().CompareTo(baseline!);
        Require(changes.Any(r => r.Id.Package == "mole" && r.LoadedDelta > 0), "Map assets appear in the comparison.");
        Key(KeyCode.F10);
        string CSV(string name) => Encoding.UTF8.GetString(Storage!.UserData.Read($"diagnostics/{name}.csv")!);
        Require(CSV("frames").Contains("draw_calls") && CSV("resources").Contains("mole:"),
            "Exports contain engine samples and resource IDs.");
        Key(KeyCode.F9);
        Require(Diagnostics.Baseline == null, "F9 clears the comparison.");
        for (int i = 0; i < 7 && Diagnostics.Enabled; ++i)
        {
            Key(KeyCode.F8);
            yield return true;
        }
        Require(!Diagnostics.Enabled && Resources.DiagnosticsLevel == level, "Exiting restores the previous diagnostics level.");
    }
}
