using MoleWorld.Simulation;

namespace MoleWorld.Client;

/// <summary>Replaces this local player's scheduled notifications. An empty list clears them.</summary>
public interface IManorReminderSink
{
    void Replace(IReadOnlyList<ManorReminder> reminders);
}
