using System.Globalization;
using System.Text;
using WindEngine.Diagnostics;
using WindEngine.Input;
using WindEngine.Resources;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private ResourceDiagnosticsLevel previousResourceLevel;

    // Diagnostics are opt-in and scoped to this process. The engine owns the overlay and frame history.
    private bool DiagnosticKey(KeyCode key)
    {
        if (key == KeyCode.F8)
        {
            if (Diagnostics.Page == DiagnosticsPage.Hidden)
            {
                previousResourceLevel = Resources.DiagnosticsLevel;
                Resources.DiagnosticsLevel = ResourceDiagnosticsLevel.Detailed;
                Diagnostics.Page = DiagnosticsPage.Overview;
            }
            else if (Diagnostics.Page == DiagnosticsPage.Audio)
            {
                Diagnostics.Enabled = false;
                Diagnostics.Baseline = null;
                Resources.DiagnosticsLevel = previousResourceLevel;
            }
            else Diagnostics.Page++;
            return true;
        }
        if (Diagnostics.Page == DiagnosticsPage.Hidden) return false;
        if (key == KeyCode.F9)
        {
            Diagnostics.Baseline = Diagnostics.Baseline == null ? Diagnostics.CaptureSnapshot() : null;
            Diagnostics.Page = DiagnosticsPage.Resources;
            return true;
        }
        if (key != KeyCode.F10) return false;
        if (Storage == null) return true;
        try
        {
            using var frames = new StringWriter(CultureInfo.InvariantCulture);
            Diagnostics.WriteCsv(frames);
            Storage.UserData.Write("diagnostics/frames.csv", Encoding.UTF8.GetBytes(frames.ToString()));
            var snapshot = Diagnostics.CaptureSnapshot();
            var csv = new StringBuilder("id,leases,resident_bytes,sync_reads,background_reads,load_ms\n");
            foreach (var row in snapshot.Resources)
            {
                var stats = row.Statistics;
                if (!row.IsLoaded && stats.SynchronousReadCount + stats.BackgroundReadCount == 0) continue;
                csv.AppendLine(FormattableString.Invariant(
                    $"{row.Id},{row.LeaseCount},{row.ResidentTextureBytes},{stats.SynchronousReadCount},{stats.BackgroundReadCount},{stats.TotalLoadTime.TotalMilliseconds:F4}"));
            }
            Storage.UserData.Write("diagnostics/resources.csv", Encoding.UTF8.GetBytes(csv.ToString()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(e.Message);
        }
        return true;
    }
}
