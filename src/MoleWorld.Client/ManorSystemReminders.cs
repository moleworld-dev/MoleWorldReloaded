using WindEngine.App.Services;
using System.Globalization;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

internal sealed class ManorSystemReminders(SystemNotifications notifications, Func<string> title) : IManorReminderSink
{
    public void Replace(IReadOnlyList<ManorReminder> reminders) =>
        _ = notifications.ReplaceAsync(reminders.Select(r => new LocalNotification(r.Id, r.Due, title(), r.Text,
            r.CropTile is { } t ? FormattableString.Invariant($"{r.Id}/{t.X}/{t.Y}") : r.Id)));

    internal static bool TryRead(string payload, out Tile? tile)
    {
        tile = null;
        if (payload is "resident-return" or "seven-day-return") return true;
        if (payload.Split('/') is not [("crop-mature" or "crop-wither"), var sx, var sy] ||
            !int.TryParse(sx, NumberStyles.None, CultureInfo.InvariantCulture, out int x) ||
            !int.TryParse(sy, NumberStyles.None, CultureInfo.InvariantCulture, out int y)) return false;
        tile = new(x, y);
        return true;
    }
}
