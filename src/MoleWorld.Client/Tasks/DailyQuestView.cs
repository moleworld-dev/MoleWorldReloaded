using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed partial class DailyQuestView(StoryJournal journal)
{
    private enum Page { Quest, Calendar, StampExchange }
    private static readonly Rect Monthly = new(746, 543, 138, 46);
    internal static readonly IpadUi.Placement Accept = new(IpadUi.QuestOkButton.X, IpadUi.QuestOkButton.Y + 60),
        Skip = new(IpadUi.QuestOkButton.X, IpadUi.QuestOkButton.Y - 10);
    internal static readonly IpadUi.Placement WorkSend = new(IpadUi.QuestLaterButton.X - 21, IpadUi.QuestLaterButton.Y + 140),
        WorkLater = new(IpadUi.QuestLaterButton.X, IpadUi.QuestLaterButton.Y + 60),
        WorkSkip = new(IpadUi.QuestLaterButton.X, IpadUi.QuestLaterButton.Y - 16);
    private static readonly Rect Sign = new(186, 500, 170, 50), Patch = new(398, 500, 237, 50);
    private ResidentMessageBox? patchMessage, signReceipt;
    private DailyRequest? request;
    internal bool CalendarPromptOpen => page == Page.Calendar && Prompt != null;
    internal ResidentMessageBox? Prompt => page switch
    {
        Page.Calendar => signReceipt ?? patchMessage,
        Page.StampExchange => stampMessage,
        _ => request?.Box
    };

    private int quotedShells;

    private Page page;
    private int selectedDate;
    private DateOnly lastDate;


    internal void Open(FarmGame game, DateTimeOffset now)
    {
        patchMessage = signReceipt = null;
        request = null;
        quotedShells = 0;
        game.OpenDaily(now);
        lastDate = game.DailyDate;
        selectedDate = lastDate.Day;
        page = Page.Quest;
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now, bool mainVillage, bool embedded = false)
    {
        game.OpenDaily(now);
        if (lastDate != game.DailyDate && page == Page.StampExchange) RefreshStampShelf(game);
        else if (lastDate != game.DailyDate)
        {
            bool calendar = page == Page.Calendar;
            Open(game, now);
            if (calendar) OpenCalendar(game);
        }
        if (page == Page.StampExchange) { DrawStampShelf(g, hud, content, game); return; }
        if (page == Page.Calendar) { DrawCalendar(g, hud, content, game, embedded); return; }
        string face = mainVillage ? "meisen" : "molele";
        if (request != null)
        {
            ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
            request.Box.Draw(g, hud, content);
            return;
        }

        if (game.CurrentDailyQuest is not {} job)
        {
            var completed = game.DailyQueue.Select((id, index) =>
                $"{journal.FindQuest("daily", id)?.Title}　{(game.IsDailyRewardClaimed(index) ? "已领取" : "已跳过")}");
            QuestDialog.Draw(g, hud, content, face, "今日委托已结束", string.Join("　", completed), "查看签到日历", "");
            QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
            return;
        }
        var quest = journal.FindQuest("daily", job.Id)!;
        bool ready = game.CanClaimDailyQuest;
        bool running = game.DailyQuestAccepted && !ready;
        string progress = !running ? "" : job.Action == "work" ? WorkRecallView.Remaining(game, game.DailyWorkRemaining)
            : job.Action is "build" or "harvest" ? content.Format($"剩余数量: x{job.Goal - game.DailyProgress}") : "";
        QuestDialog.DrawDaily(g, hud, content, face, ready ? "任务完成！" : quest.Title,
            ready ? quest.Completion : quest.Offer, ready ? "" : quest.Hint, progress,
            game.DailyTimeLeft, running ? 0 : job.Experience, running ? 0 : job.Gold);
        if (game.DailyWork is { } work) DrawWorkSpeed(g, content, work);

        if (game.CanClaimDailyQuest) QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
        else if (!game.DailyQuestAccepted && job.Action == "work")
        {
            QuestDialog.Image(g, content, "QuestDispatch", WorkSend);
            QuestDialog.Image(g, content, "QuestLater", WorkLater);
            QuestDialog.Image(g, content, "QuestSkip", WorkSkip);
        }
        else
        {
            QuestDialog.Image(g, content, "QuestConfirm", Accept);
            QuestDialog.Image(g, content, "QuestSkip", Skip);
        }
    }

    private static void Center(DrawingContext g, ManorContent content, string id, int x, int y)
    {
        var image = content.Activities.Get(id);
        g.DrawImage(image, x - image.Width / 2, y - image.Height / 2);
    }

    private static void Digits(DrawingContext g, ManorContent content, string id, int number, int x, int y, float scale)
    {
        var image = content.Activities.Get(id);
        int width = image.Width / 10, w = (int)Math.Round(width * scale), h = (int)Math.Round(image.Height * scale);
        string digits = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        x -= digits.Length * w / 2;
        foreach (char digit in digits)
        {
            g.DrawImage(image, new Rect(x, y - h / 2, w, h), new Rect((digit - '0') * width, 0, width, image.Height));
            x += w;
        }
    }

    private void DrawCalendar(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, bool embedded)
    {
        var today = game.DailyDate;
        g.ColorizeImages = false;
        if (signReceipt != null)
        {
            if (!embedded) ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
            signReceipt.Draw(g, hud, content);
            return;
        }
        if (!embedded) QuestBulletin.CenterLayer(g, content, true, false);
        Center(g, content, "DailyCalendar", 512, 384);
        Center(g, content, "StampExchangeOpen", 803, 369);
        Center(g, content, "DailySignTitle", 414, 191);
        Center(g, content, "QuestMonth", 160, 244);
        Digits(g, content, "QuestMonthDigits", today.Month, 125, 238, today.Month < 10 ? .9f : .7f);
        for (int day = 1; day <= DateTime.DaysInMonth(today.Year, today.Month); day++)
        {
            Rect cell = CalendarCell(day);
            int x = cell.X + cell.Width / 2, y = cell.Y + cell.Height / 2;
            Center(g, content, day == today.Day && !game.IsDateSigned(day) ? "DailyToday" : "DailyCell", x, y);
            Digits(g, content, "QuestDaysDigits", day, x, y, .92f);
            if (game.IsDateSigned(day)) Center(g, content, "DailyFootprint", x + 16, y - 12);
            else if (day == selectedDate && day < today.Day) Center(g, content, "QuestDateSelection", x, y);
        }
        Center(g, content, game.IsDateSigned(today.Day) ? "QuestSigned" : "QuestSignButton", 271, 525);
        string patchArt = game.PatchCost > 0 ? $"QuestPatch{game.PatchCost}" :
            game.PatchShellCost > 0 ? $"QuestPatchShell{game.PatchShellCost}" : "QuestPatchExhausted";
        if (game.PatchCost > 0 || game.PatchShellCost > 0) Center(g, content, "QuestPatchBack", 516, 525);
        Center(g, content, patchArt, 516, 525);
        hud.Text(g, content.Format($"您拥有{game.Footprints}个脚印！"), 707, 232, 24, new(255, 0, 0));
        hud.Wrap(g, "脚印可以兑换各种礼品哦！脚印可以累计到下月，并且永久有效！", new(706, 272, 200, 70), 18, Color.Black, 21);
        hud.Text(g, "全勤奖励", 789, 421, 22, new(255, 0, 0));
        hud.Wrap(g, "每月全部都踩满（包括补踩）的小摩尔可以在最后一天获得额外的10个“脚印”哦！", new(724, 455, 200, 90), 18, Color.Black, 21);
        Center(g, content, game.CanClaimFullMonth ? "QuestMonthReward" : "QuestMonthRewardUnavailable", 815, 566);
        hud.Wrap(g, "点击“每天踩一踩”可以获得小摩尔的\"脚印\"1个，每天限踩一次，每月3次补踩机会，升级到VIP3每月能获得更多补踩机会哦！",
            new(148, 582, 550, 50), 18, Color.Black, 21);
        if (patchMessage != null)
        {
            ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
            patchMessage.Draw(g,hud,content);
        }
    }

    internal object ControlState(FarmGame game) =>
        (page, game.DailyDate, game.CurrentDailyQuest?.Id, game.DailyQuestAccepted, game.CanClaimDailyQuest);

    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, bool embedded)
    {
        if (Prompt != null) yield break;
        if (page == Page.StampExchange)
        {
            foreach (var button in StampControls(game, clock)) yield return button;
            yield break;
        }
        if (page == Page.Calendar)
        {
            yield return QuestControl.Command(new(734, 346, 138, 46), "脚印兑换", () => RefreshStampShelf(game));
            yield return new(QuestBulletin.Back, "返回", () => QuestBookAction.Close);
            if (!embedded) yield return new(QuestBulletin.Previous, "活动", () => QuestBookAction.OpenEvents);
            if (!game.IsDateSigned(game.DailyDate.Day))
                yield return QuestControl.Command(Sign, "签到", () => SignFeedback(game.SignDaily(clock()), game));
            if (game.PatchCost > 0 || game.PatchShellCost > 0)
                yield return QuestControl.Command(Patch, "补踩", () => OfferPatch(game, clock()));
            if (game.CanClaimFullMonth)
                yield return QuestControl.Command(Monthly, "全勤奖励", () => SignFeedback(game.ClaimFullMonth(clock()), game));
            for (int i = 1; i < game.DailyDate.Day; i++)
            {
                int day = i;
                yield return QuestControl.Command(CalendarCell(day), game.FormatMessage($"{day} 日"), () =>
                {
                    if (!game.IsDateSigned(day)) selectedDate = day;
                });
            }
        }
        else if (game.CanClaimDailyQuest || game.CurrentDailyQuest == null)
            yield return new(QuestDialog.Ok, "确定", () => ConfirmQuest(game, clock()));
        else if (!game.DailyQuestAccepted && game.CurrentDailyQuest.Action == "work")
        {
            yield return QuestControl.Command(QuestDialog.At(WorkSkip, 92, 39), "跳过", () => AskSkip(game));
            yield return new(QuestDialog.At(WorkLater, 163, 52), "稍后", () => QuestBookAction.Close);
            yield return new(QuestDialog.At(WorkSend, 163, 52), "派遣", () => ConfirmQuest(game, clock()));
        }
        else
        {
            if (game.DailyWork != null)
                yield return QuestControl.Command(SpeedButton, "加速派遣", () => AskSpeed(game, clock()));
            yield return QuestControl.Command(QuestDialog.At(Skip, 92, 39), "跳过", () => AskSkip(game));
            yield return new(QuestDialog.At(Accept, 122, 52), "确定", () => ConfirmQuest(game, clock()));
        }
    }

    private void AskSkip(FarmGame game)
    {
        if (game.CurrentDailyQuest is { } job && !game.CanClaimDailyQuest)
            request = DailyRequest.Skip(game.DailyDate.DayNumber, job.Id);
    }

    private void AskSpeed(FarmGame game, DateTimeOffset now)
    {
        game.OpenDaily(now);
        if (lastDate != game.DailyDate || game.DailyWork is not { } work) return;
        request = DailyRequest.Speed(work, game.BonusCurrency,
            game.FormatMessage($"你想用{work.Shells}个超级贝壳来让摩尔立刻完成工作吗？"));
    }

    private QuestBookAction ConfirmQuest(FarmGame game, DateTimeOffset now)
    {
        game.OpenDaily(now);
        if (lastDate != game.DailyDate) return QuestBookAction.None;
        if (game.CurrentDailyQuest is not { } job) { OpenCalendar(game); return QuestBookAction.None; }
        if (game.CanClaimDailyQuest) game.ClaimDailyQuest(job.Id, now);
        else if (game.DailyQuestAccepted)
            return job.Action == "build" ? QuestBookAction.OpenDailyStore : QuestBookAction.Close;
        else if (job.Action == "work" && job.Quantity >= game.DailyTimeLeft)
        {
            request = DailyRequest.OutOfTime(lastDate.DayNumber, job.Id);
            return QuestBookAction.None;
        }
        else if (!game.AcceptDailyQuest(job.Id, now) && job.Action == "work") return QuestBookAction.ResidentShortage;
        return QuestBookAction.Close;
    }


    internal QuestBookAction AnswerPrompt(bool accepted, FarmGame game, DateTimeOffset now)
    {
        if (page == Page.StampExchange) return ResolveStamp(accepted, game, now);
        if (request is { } pending)
        {
            request = null;
            game.OpenDaily(now);
            if (accepted && game.DailyDate.DayNumber == pending.Day && game.CurrentDailyQuest?.Id == pending.Id &&
                !game.CanClaimDailyQuest)
            {
                if (pending.Choice == DailyChoice.Skip) game.SkipDailyQuest(pending.Id, now);
                if (pending.Choice == DailyChoice.Speed) game.SpeedDailyWork(pending.Quote, now);
                if (pending.Choice == DailyChoice.Shells && game.DailyWork is { } work && pending.Quote.Covers(work))
                    return QuestBookAction.OpenShellStore;
            }
            return QuestBookAction.Close;
        }
        if (signReceipt != null) signReceipt = null;
        else ResolvePatch(accepted, game, now);
        return QuestBookAction.None;
    }

    internal void OpenCalendar(FarmGame game) { page = Page.Calendar; selectedDate = game.DailyDate.Day; }

    // Return null for the task book's own navigation keys.
    internal QuestBookAction? Key(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (Prompt != null) return QuestBookAction.None;
        if (page == Page.Calendar && key == (KeyCode)'E') RefreshStampShelf(game);
        else if (key == (KeyCode)'C') ToggleCalendar(game);
        else if (key is KeyCode.Return or KeyCode.Space)
        {
            if (page == Page.Quest) return ConfirmQuest(game, now);
            if (selectedDate == game.DailyDate.Day) SignFeedback(game.SignDaily(now), game);
            else OfferPatch(game, now);
        }
        else if (key is KeyCode.Back or KeyCode.Escape && page != Page.Quest) page = Page.Quest;
        else if (page == Page.Calendar && key is KeyCode.Left or KeyCode.Right or KeyCode.Up or KeyCode.Down)
        {
            int delta = key switch { KeyCode.Left => -1, KeyCode.Right => 1, KeyCode.Up => -7, _ => 7 };
            selectedDate = Math.Clamp(selectedDate + delta, 1, game.DailyDate.Day);
        }
        else if (page == Page.Calendar && key == (KeyCode)'M') SignFeedback(game.ClaimFullMonth(now), game);
        else if (page == Page.Quest && key == (KeyCode)'S') AskSkip(game);
        else if (page == Page.Quest && key == (KeyCode)'Q') AskSpeed(game, now);
        else return null;
        return QuestBookAction.None;
    }


    private void OfferPatch(FarmGame game, DateTimeOffset now)
    {
        game.OpenDaily(now);
        if (lastDate != game.DailyDate || game.PatchCost == 0 && game.PatchShellCost == 0) return;
        quotedShells = 0;
        if (selectedDate >= game.DailyDate.Day || game.IsDateSigned(selectedDate))
            patchMessage = ResidentMessageBox.Notice("要先选择要补踩的日期哦！");
        else if (game.PatchCost > game.Coins)
            patchMessage = ResidentMessageBox.Notice("摩尔豆不足哦！需要现在去用超级贝壳兑换一些摩尔豆吗？");
        else if (game.PatchShellCost > game.BonusCurrency)
            patchMessage = ResidentMessageBox.Notice("超级贝壳可是很有用的，要来点吗？");
        else if (game.PatchShellCost > 0)
        {
            quotedShells = game.PatchShellCost;
            patchMessage = ResidentMessageBox.Confirm(game.FormatMessage($"你想用{quotedShells}个超级贝壳来补踩吗？"));
        }
        else SignFeedback(game.PatchDailySign(now, selectedDate), game);
    }

    // closeDailySignLayer uses MessageBox type 8. Its callback reopens the calendar at today.
    private void SignFeedback(bool credited, FarmGame game)
    {
        if (!credited) return;
        selectedDate = game.DailyDate.Day;
        signReceipt = ResidentMessageBox.Notice("恭喜你成功踩上了小脚印哦！活动中心还有更多精彩，快去看看吧！", 1.2f);
    }

    private void ResolvePatch(bool? answer, FarmGame game, DateTimeOffset now)
    {
        if (!answer.HasValue) return;
        game.OpenDaily(now);
        bool confirm = answer.Value && quotedShells > 0 && lastDate == game.DailyDate && quotedShells == game.PatchShellCost;
        patchMessage = null;
        quotedShells = 0;
        if (confirm) SignFeedback(game.PatchDailySign(now, selectedDate), game);
    }

    private void ToggleCalendar(FarmGame game)
    {
        page = page == Page.Calendar ? Page.Quest : Page.Calendar;
        selectedDate = game.DailyDate.Day;
    }
    private static Rect CalendarCell(int day)
    {
        int index = day - 1;
        return new((int)Math.Round(66.5 + 891 * (.159 + (index % 7) * .078)) - 31,
            (int)Math.Round(108.5 + 551 * (.306 + (index / 7) * .0875)) - 23, 62, 46);
    }
}
