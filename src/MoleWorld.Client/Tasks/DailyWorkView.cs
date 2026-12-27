using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;

namespace MoleWorld.Client.Tasks;

internal enum DailyChoice { Skip, Speed, Shells, Recruit, Notice }

internal sealed record DailyRequest(int Day, int Id, DailyChoice Choice, ResidentMessageBox Box, DailyWorkQuote Quote = default)
{
    internal static DailyRequest Skip(int day, int id) =>
        new(day, id, DailyChoice.Skip, ResidentMessageBox.Confirm("您确定跳过该任务吗？"));

    internal static DailyRequest OutOfTime(int day, int id) =>
        new(day, id, DailyChoice.Notice, ResidentMessageBox.Notice("日常任务剩余时间内无法完成该任务，请跳过该任务！"));

    internal static DailyRequest Speed(DailyWorkQuote quote, int balance, string confirmation) =>
        balance < quote.Shells
            ? new(quote.Day, quote.QuestId, DailyChoice.Shells, ResidentMessageBox.Confirm("超级贝壳可是很有用的，要来点吗？"), quote)
            : new(quote.Day, quote.QuestId, DailyChoice.Speed, ResidentMessageBox.Confirm(confirmation), quote);
}

internal sealed partial class DailyQuestView
{
    // DailyQuestLayer positions this button 80 iPad points above the raised confirm button.
    private static readonly IpadUi.Placement SpeedPoint = new(Accept.X, Accept.Y + 80);
    internal static readonly Rect SpeedButton = QuestDialog.At(SpeedPoint, 132, 104);

    internal static void DrawWorkSpeed(DrawingContext g, ManorContent content, DailyWorkQuote work) =>
        WorkRecallView.DrawPrice(g, content, work.Shells, SpeedPoint, 25);
}
