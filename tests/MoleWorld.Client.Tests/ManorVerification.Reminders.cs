using WindEngine.Input;
using WindEngine.App.Services;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed class ReminderRecorder : IManorReminderSink
{
    internal List<ManorReminder[]> Deliveries { get; } = [];
    internal int ExpectedAfterExit { get; set; }

    internal static void VerifySystemAdapter()
    {
        LocalNotification[] batch = [];
        using var service = new SystemNotifications(NotificationDelivery.SystemScheduled, () => Task.FromResult(true),
            items => { batch = items.ToArray(); return Task.FromResult(true); });
        var adapter = new ManorSystemReminders(service, () => "摩尔庄园");
        var when = DateTimeOffset.UtcNow.AddDays(1);
        var plot = new Tile(3, 7);
        adapter.Replace([new("crop-wither", when, "即将枯萎", plot), new("seven-day-return", when.AddDays(7), "欢迎回来")]);
        if (batch is not [{ Title: "摩尔庄园", Body: "即将枯萎" }, { Id: "seven-day-return" }] ||
            batch[0].Due != when || !ManorSystemReminders.TryRead(batch[0].Payload, out var tile) || tile != plot ||
            !ManorSystemReminders.TryRead(batch[1].Payload, out tile) || tile != null ||
            ManorSystemReminders.TryRead("crop-mature/5/-1", out _) || ManorSystemReminders.TryRead("https://example.com", out _))
            throw new Exception("Incorrect system notification or activation target.");
        adapter.Replace([]);
        if (batch.Length != 0) throw new Exception("Failed to clear native reminders.");
        Console.WriteLine("PASS Manor notification deadlines, localized text, crop activation and cancellation.");
    }
    public void Replace(IReadOnlyList<ManorReminder> reminders) => Deliveries.Add(reminders.ToArray());
}

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyReminderLifecycle(ReminderRecorder recorder)
    {
        const uint activateApp = 0x001c;
        void Activate(bool active) => NicknameMessage(NameWindow, activateApp, active ? 1u : 0u, 0);
        Activate(true);
        yield return true;
        Require(recorder.Deliveries is [.., { Length: 0 }], "launch clears prior schedules");
        Notifications.ReceiveActivation("seven-day-return");
        yield return true;
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        var field = Game.Map.Plots.Single(t => Game.GetPlantId(t) == FarmGame.SpinachId);
        testTime = testTime.AddMinutes(10);
        Require(Game.FinishField(field, CurrentTime), "cleared the initial spinach");
        Require(Game.SowField(field, FarmGame.SpinachId, CurrentTime, workerFrom: null), "sowed the reminder field");
        Activate(false);
        yield return true;
        var scheduled = recorder.Deliveries[^1];
        Require(scheduled is [{ Id: "crop-mature" }, { Id: "seven-day-return" }] &&
                scheduled[0].CropTile == field && scheduled[0].Due == CurrentTime.AddSeconds(10) &&
                scheduled[1].Due == CurrentTime.AddDays(7), "leaving hands both absolute deadlines to the host");
        Activate(true);
        yield return true;
        Require(recorder.Deliveries[^1].Length == 0, "returning to the foreground cancels the pending reminders");
        testTime = testTime.AddSeconds(1);
        recorder.ExpectedAfterExit = recorder.Deliveries.Count + 1;
        Console.WriteLine($"Real WM_ACTIVATEAPP released and cleared spinach reminders at {field}; closing the active game now.");
    }
}
