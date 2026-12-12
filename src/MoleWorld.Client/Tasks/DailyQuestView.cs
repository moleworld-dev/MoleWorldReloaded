using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed partial class DailyQuestView(StoryJournal journal)
{
    private enum Page { Quest, Calendar, Skip, Receipt, StampExchange }
    private static readonly Rect Monthly = new(746, 543, 138, 46);
    internal static readonly IpadUi.Placement Accept = new(IpadUi.QuestOkButton.X, IpadUi.QuestOkButton.Y + 60),
        Skip = new(IpadUi.QuestOkButton.X, IpadUi.QuestOkButton.Y - 10);
    internal static readonly IpadUi.Placement WorkSend = new(IpadUi.QuestLaterButton.X - 21, IpadUi.QuestLaterButton.Y + 140),
        WorkLater = new(IpadUi.QuestLaterButton.X, IpadUi.QuestLaterButton.Y + 60),
        WorkSkip = new(IpadUi.QuestLaterButton.X, IpadUi.QuestLaterButton.Y - 16);
    private static readonly Rect Sign = new(186, 500, 170, 50), Patch = new(398, 500, 237, 50);
    private ResidentMessageBox? patchMessage;
    internal bool CalendarPromptOpen => page == Page.Calendar && patchMessage != null;
    internal ResidentMessageBox? Prompt => page == Page.Calendar ? patchMessage : page == Page.StampExchange ? stampMessage : null;
    private int quotedShells;

    private Page page;
    private int selectedDate, shownId;
    private DateOnly lastDate;
    private string receipt = "";

    internal void Open(FarmGame game, DateTimeOffset now)
    {
        patchMessage = null;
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
        if (page == Page.Skip)
        {
            QuestDialog.Draw(g, hud, content, face, "跳过这项委托？", "跳过后将放弃这项委托的报酬，继续下一项。", "", "");
            QuestDialog.Image(g, content, "QuestConfirm", Accept);
            QuestDialog.Image(g, content, "QuestLater", IpadUi.QuestLaterButton);
            return;
        }
        if (page == Page.Receipt)
        {
            var entry = journal.FindQuest("daily", shownId);
            QuestDialog.Draw(g, hud, content, face, "任务完成！", entry?.Completion ?? "", "已领取　" + receipt, "");
            QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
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
        string progress = !game.DailyQuestAccepted ? "" : game.CanClaimDailyQuest ? "可领取奖励"
            : job.Action == "work" ? content.Format($"外出居民 {game.DailyWorkingResidents}　剩余 {TimeSpan.FromSeconds(game.DailyWorkRemaining):c}")
            : content.Format($"进度 {game.DailyProgress} / {job.Goal}");
        if (job.Action == "work" && !game.DailyQuestAccepted && job.Objects[0] > game.AvailableResidentCount)
            progress = content.Format($"需要 {job.Objects[0]} 名空闲居民");
        QuestDialog.Draw(g, hud, content, face, quest.Title, quest.Offer, quest.Hint, progress);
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
        var image = content.Picture(id);
        g.DrawImage(image, x - image.Width / 2, y - image.Height / 2);
    }

    private static void Digits(DrawingContext g, ManorContent content, string id, int number, int x, int y, float scale)
    {
        var image = content.Picture(id);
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
        g.SetColorizeImages(false);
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
        string reward = game.IsDateSigned(today.Day)
            ? content.Format($"今天已签到，明天还可领{FarmGame.DailySignShells}个超级贝壳。")
            : content.Format($"点击“每天踩一踩”，领{FarmGame.DailySignShells}个超级贝壳和1个脚印。");
        hud.Text(g, reward, 148, 588, 18, Color.Black);
        hud.Text(g, content.Format($"补踩可得1个脚印，本月最多可补踩{game.MonthlyPatchLimit}次。"), 148, 609, 18, Color.Black);
        patchMessage?.Draw(g,hud,content);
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
            yield return QuestControl.Command(Sign, "签到", () => { selectedDate = game.DailyDate.Day; game.SignDaily(clock()); });
            yield return QuestControl.Command(Patch, "补踩", () => OfferPatch(game, clock()));
            yield return QuestControl.Command(Monthly, "全勤奖励", () => game.ClaimFullMonth(clock()));
            for (int i = 1; i < game.DailyDate.Day; i++)
            {
                int day = i;
                yield return QuestControl.Command(CalendarCell(day), game.FormatMessage($"{day} 日"), () =>
                {
                    if (!game.IsDateSigned(day)) selectedDate = day;
                });
            }
        }
        else if (page == Page.Skip)
        {
            yield return QuestControl.Command(QuestDialog.At(Accept, 122, 52), "跳过委托", () => Confirm(game, clock()));
            yield return QuestControl.Command(QuestDialog.Later, "取消", () => page = Page.Quest);
        }
        else if (page == Page.Receipt || game.CanClaimDailyQuest || game.CurrentDailyQuest == null)
        {
            yield return QuestControl.Command(QuestDialog.Ok, "确定", () => Confirm(game, clock()));
        }
        else if (!game.DailyQuestAccepted && game.CurrentDailyQuest.Action == "work")
        {
            yield return QuestControl.Command(QuestDialog.At(WorkSkip, 92, 39), "跳过", () => page = Page.Skip);
            yield return new(QuestDialog.At(WorkLater, 163, 52), "稍后", () => QuestBookAction.Close);
            yield return new(QuestDialog.At(WorkSend, 163, 52), "派遣", () => StartQuest(game, clock()));
        }
        else
        {
            yield return QuestControl.Command(QuestDialog.At(Skip, 92, 39), "跳过", () => page = Page.Skip);
            yield return new(QuestDialog.At(Accept, 122, 52), "确定", () => StartQuest(game, clock()));
        }
    }

    private QuestBookAction StartQuest(FarmGame game, DateTimeOffset now)
    {
        if (!game.DailyQuestAccepted) Confirm(game, now);
        return game.DailyQuestAccepted ? QuestBookAction.Close : QuestBookAction.None;
    }

    internal QuestBookAction AnswerPrompt(bool accepted, FarmGame game, DateTimeOffset now)
    {
        if (page == Page.StampExchange) return ResolveStamp(accepted, game, now);
        ResolvePatch(accepted, game, now);
        return QuestBookAction.None;
    }

    internal void OpenCalendar(FarmGame game) { page = Page.Calendar; selectedDate = game.DailyDate.Day; }

    // Return false for the task book's own navigation keys.
    internal bool Key(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (page == Page.Calendar && patchMessage != null) return true;
        if (page == Page.Calendar && key == (KeyCode)'E') RefreshStampShelf(game);
        else if (key == (KeyCode)'C') ToggleCalendar(game);
        else if (key is KeyCode.Return or KeyCode.Space) Confirm(game, now);
        else if (key is KeyCode.Back or KeyCode.Escape && page != Page.Quest) page = Page.Quest;
        else if (page == Page.Calendar && key is KeyCode.Left or KeyCode.Right or KeyCode.Up or KeyCode.Down)
        {
            int delta = key switch { KeyCode.Left => -1, KeyCode.Right => 1, KeyCode.Up => -7, _ => 7 };
            selectedDate = Math.Clamp(selectedDate + delta, 1, game.DailyDate.Day);
        }
        else if (page == Page.Calendar && key == (KeyCode)'M') game.ClaimFullMonth(now);
        else if (page == Page.Quest && key == (KeyCode)'S' && game.CurrentDailyQuest != null && !game.CanClaimDailyQuest)
            page = Page.Skip;
        else return false;
        return true;
    }

    private void Confirm(FarmGame game, DateTimeOffset now)
    {
        if (page == Page.Calendar)
        {
            if (selectedDate == game.DailyDate.Day) game.SignDaily(now);
            else OfferPatch(game, now);
        }
        else if (page == Page.Receipt) page = Page.Quest;
        else if (game.CurrentDailyQuest is {} job)
        {
            if (page == Page.Skip)
            {
                game.SkipDailyQuest(job.Id, now);
                page = Page.Quest;
            }
            else if (game.CanClaimDailyQuest && game.ClaimDailyQuest(job.Id, now))
            {
                shownId = job.Id;
                receipt = Reward(game, job);
                page = Page.Receipt;
            }
            else game.AcceptDailyQuest(job.Id, now);
        }
        else ToggleCalendar(game);
    }

    private void OfferPatch(FarmGame game, DateTimeOffset now)
    {
        game.OpenDaily(now);
        if (lastDate != game.DailyDate || game.PatchCost == 0 && game.PatchShellCost == 0) return;
        quotedShells = 0;
        if (selectedDate >= game.DailyDate.Day || game.IsDateSigned(selectedDate))
            patchMessage = ResidentMessageBox.Notice("要先选择要补踩的日期哦！");
        else if (game.PatchCost > game.Coins)
            patchMessage = ResidentMessageBox.Notice(game.FormatMessage($"补踩需要{game.PatchCost}摩尔豆。"));
        else if (game.PatchShellCost > game.BonusCurrency)
            patchMessage = ResidentMessageBox.Notice(game.FormatMessage($"补踩需要{game.PatchShellCost}个超级贝壳。"));
        else if (game.PatchShellCost > 0)
        {
            quotedShells = game.PatchShellCost;
            patchMessage = ResidentMessageBox.Confirm(game.FormatMessage($"你想用{quotedShells}个超级贝壳来补踩吗？"));
        }
        else game.PatchDailySign(now, selectedDate);
    }

    private void ResolvePatch(bool? answer, FarmGame game, DateTimeOffset now)
    {
        if (!answer.HasValue) return;
        game.OpenDaily(now);
        if (answer.Value && quotedShells > 0 && lastDate == game.DailyDate && quotedShells == game.PatchShellCost)
            game.PatchDailySign(now, selectedDate);
        patchMessage = null;
        quotedShells = 0;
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
    private static string Reward(FarmGame game, DailyManorQuest job) => job.Gold > 0
        ? game.FormatMessage($"{job.Experience} 经验、{job.Gold} 摩尔豆") : game.FormatMessage($"{job.Experience} 经验");
}
