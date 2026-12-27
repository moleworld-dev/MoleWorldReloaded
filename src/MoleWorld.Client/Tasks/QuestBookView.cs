using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal enum QuestBookAction
{
    None, Close, Accept, Claim, OpenStory, SelectSpinach, SelectPotato, DispatchResidents, PlaceGift,
    OpenCaribbean, OpenFestivalDivine, OpenSpringExchange, OpenGreenRiceExchange, OpenKiteExchange, PlaySpring, OpenSign, OpenEvents, PlaceStampGift, SaveGift, OpenResidents, OpenLocalCode,
    ResidentShortage, OpenDailyStore, OpenShellStore
}

internal sealed class QuestBookView(StoryJournal journal, WorkRecallView recall, ManorContent art)
{
    private enum Page { Active, History, Review, Daily, Events }
    private static readonly Rect PrevPage = new(176, 599, 120, 42), NextPage = new(730, 599, 120, 42);
    private const int Rows = 5;
    private readonly StoryQuest[] farm = journal.Quests.Where(q => q.Series == "farm").ToArray();
    private readonly DailyQuestView daily = new(journal);
    private readonly EventQuestView events = new(journal, art);
    private DateTimeOffset shownTime = DateTimeOffset.UtcNow;
    private Page page;
    private int viewedId, row, lastActiveId = -1;
    private StoryQuest[] completed = [];

    internal int StoryId => ReadNumber(journal.FindQuest("farm", viewedId), "story");
    internal int StampGiftId => daily.StampGiftId;
    internal ManorLevelGift? LastLevelGift => events.LastLevelGift;
    internal StoryJournal? FestivalReader => page == Page.Events ? events.Festivals.ActiveReader : null;
    internal SpringPoemView? ActiveSpring => page == Page.Events ? events.Festivals.ActiveSpring : null;
    internal bool RecallPromptOpen => page == Page.Active && recall.IsOpen;
    internal bool ShowingMainQuest => page == Page.Active;
    internal ResidentMessageBox? Prompt => page == Page.Daily ? daily.Prompt : page == Page.Events ? events.Prompt : null;
    internal bool OffersDispatch(FarmGame game) => ShowingMainQuest && CanDispatch(game);

    internal QuestBookAction ActivateMainControl(FarmGame game, DateTimeOffset now)
    {
        shownTime = now;
        return Confirm(game);
    }

    internal void Open() { recall.Reset(); page = Page.Active; }
    internal void OpenEvents(bool club, bool showAssignment = false) { events.Open(club, showAssignment); page = Page.Events; }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset? clock = null, bool mainVillage = true)
    {
        shownTime = clock ?? DateTimeOffset.UtcNow;
        if (page == Page.Events && events.Festivals.Reading) { events.Festivals.DrawStory(g, hud, content, game, shownTime); return; }
        g.ColorizeImages = false;
        if (page == Page.History)
            ManorHud.Panel(g, new Rect(95, 172, 816, 484), ManorHud.Brown, ManorHud.Cream);
        if (page == Page.Events) { events.Draw(g, hud, content, game, shownTime, mainVillage); return; }
        if (page == Page.Daily)
        {
            daily.Draw(g, hud, content, game, shownTime, mainVillage);
            return;
        }
        if (page == Page.History)
        {
            g.DrawImage(content.Picture("QuestClose"), QuestBulletin.Back.X, QuestBulletin.Back.Y);
            DrawHistory(g, hud, game);
            return;
        }

        var quest = journal.FindQuest("farm", page == Page.Active ? game.ActiveQuestId : viewedId);
        if (quest is null)
        {
            QuestDialog.Draw(g, hud, content, "puti", "庄园主线已全部完成", "", "", "");
            QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
            return;
        }
        bool active = page == Page.Active;
        bool finished = !active || game.CanClaimQuest;
        bool dispatch = active && CanDispatch(game);
        bool inProgress = active && !finished && !game.AwaitingQuestAcceptance && !dispatch;
        int left = Math.Max(0, game.QuestRequired - game.QuestProgress);
        string progress = active && game.ActiveQuest is {} upcoming && game.Level < upcoming.TakeLevel
            ? content.Format($"庄园 {upcoming.TakeLevel} 级开放") : inProgress ? game.ActiveQuest?.Action switch
        {
            "req_building" or "req_own" => content.Format($"剩余数量: x{left}"),
            "req_harvest" or "req_plant" => content.Format($"剩余{left}片"),
            "req_work" when game.QuoteWorkRecall(shownTime) is {} quote => WorkRecallView.Remaining(game, quote.RemainingSeconds),
            _ => ""
        } : "";
        // QuestLayer uses the same space for the reward, the remaining count or the dispatch clock.
        bool showReward = progress.Length == 0;
        QuestDialog.Draw(g, hud, content, string.IsNullOrWhiteSpace(quest.Speaker) ? "puti" : quest.Speaker,
            finished ? "任务完成！" : quest.Title, finished ? quest.Completion : quest.Offer, finished ? "" : quest.Hint,
            progress, showReward ? ReadNumber(quest, "rew_exp") : 0, showReward ? ReadNumber(quest, "rew_potato") : 0,
            redShellCount: true);
        if (dispatch)
        {
            QuestDialog.Image(g, content, "QuestDispatch", IpadUi.QuestSendButton);
            QuestDialog.Image(g, content, "QuestLater", IpadUi.QuestLaterButton);
        }
        else QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
        if (active) recall.Draw(g,hud,game,shownTime);
    }

    private void DrawHistory(DrawingContext g, ManorHud hud, FarmGame game)
    {
        RefreshHistory(game);
        if (completed.Length == 0)
        {
            hud.Text(g, "还没有已完成的任务", 343, 308, 26, ManorHud.Ink);
            return;
        }
        int start = row / Rows * Rows;
        for (int i = start; i < Math.Min(start + Rows, completed.Length); i++)
        {
            var rect = HistoryRow(i - start);
            var quest = completed[i];
            if (i == row) ManorHud.Panel(g, rect, new Color(195, 139, 72), new Color(255, 230, 172));
            hud.Text(g, $"{quest.Id}  {quest.Title}", rect.X + 18, rect.Y + 11, 22, ManorHud.Ink);
            if (ReadNumber(quest, "story") > 0) QuestDialog.MenuLabel(g, hud, HistoryStory(rect), "回看故事");
            hud.Text(g, RewardText(hud, quest), rect.X + 18, rect.Y + 40, 17, ManorHud.Brown);
        }
        int pages = (completed.Length + Rows - 1) / Rows;
        if (start > 0) hud.Button(g, PrevPage, "上一页");
        hud.Text(g, $"{row / Rows + 1} / {pages}", 486, 605, 20, ManorHud.Ink);
        if (start + Rows < completed.Length) hud.Button(g, NextPage, "下一页");
    }

    private void RefreshHistory(FarmGame game)
    {
        if (lastActiveId == game.ActiveQuestId) return;
        lastActiveId = game.ActiveQuestId;
        completed = farm.Where(q => game.IsQuestCompleted(q.Id)).Reverse().ToArray();
        row = Math.Clamp(row, 0, Math.Max(0, completed.Length - 1));
    }

    internal QuestBookAction AnswerPrompt(bool accepted, FarmGame game, DateTimeOffset now) =>
        page == Page.Events ? events.AnswerPrompt(accepted, game, now) : daily.AnswerPrompt(accepted, game, now);

    internal object ControlState(FarmGame game) => page switch
    {
        Page.History => (page, game.ActiveQuestId, row / Rows),
        Page.Daily => (page, daily.ControlState(game)),
        Page.Events => (page, events.ControlState(game)),
        _ => page
    };

    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Rect viewport, bool mainVillage)
    {
        if (page == Page.Events)
        {
            foreach (var button in events.Controls(game, clock, viewport, mainVillage, embedded: false))
                yield return button.Then(action =>
                {
                    if (action != QuestBookAction.OpenSign) return action;
                    ShowDaily(game, clock());
                    daily.OpenCalendar(game);
                    return QuestBookAction.None;
                });
            yield break;
        }
        if (page == Page.Daily)
        {
            foreach (var button in daily.Controls(game, clock, embedded: false))
                yield return button.Then(action =>
                {
                    if (action != QuestBookAction.OpenEvents) return action;
                    OpenEvents(false);
                    return QuestBookAction.None;
                });
            yield break;
        }
        if (page == Page.History)
        {
            RefreshHistory(game);
            yield return new(QuestBulletin.Back, "关闭", () => QuestBookAction.Close);
            int start = row / Rows * Rows;
            for (int i = start; i < Math.Min(start + Rows, completed.Length); i++)
            {
                int index = i;
                var bounds = HistoryRow(index - start);
                yield return QuestControl.Command(bounds, completed[index].Title, () =>
                {
                    row = index;
                    ReviewSelection();
                });
                if (ReadNumber(completed[index], "story") > 0)
                    yield return new(HistoryStory(bounds), "回看故事", () =>
                    {
                        row = index;
                        ReviewSelection();
                        return QuestBookAction.OpenStory;
                    });
            }
            if (start > 0) yield return QuestControl.Command(PrevPage, "上一页", () => MoveRow(-Rows));
            if (start + Rows < completed.Length) yield return QuestControl.Command(NextPage, "下一页", () => MoveRow(Rows));
        }
        else if (page == Page.Review)
        {
            yield return new(QuestDialog.Ok, "确定", () => Confirm(game));
        }
    }

    internal QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset? now = null, bool mainVillage = true)
    {
        shownTime = now ?? shownTime;
        if (page == Page.Active && recall.Key(key,game,shownTime))
            return recall.ReturnToManor ? QuestBookAction.Close : QuestBookAction.None;
        if (page == Page.Events && events.Festivals.Reading) return events.Festivals.StoryKey(key, game, shownTime);
        if (page == Page.Events && events.GiftsOpen) return events.Key(key, game, shownTime, mainVillage);
        if (page == Page.Daily && daily.StampShelfOpen) return daily.KeyStampShelf(key, game, shownTime);
        if (page == Page.Daily && daily.Prompt != null) return QuestBookAction.None;
        if (key == (KeyCode)'A') { OpenEvents(false); return QuestBookAction.None; }
        if (page == Page.Events && key is not (KeyCode.Escape or KeyCode.Back or KeyCode.Tab))
            return events.Key(key, game, shownTime, mainVillage);
        if (page == Page.Daily && daily.Key(key, game, shownTime) is { } result) return result;
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (page == Page.Review) { ShowHistory(game); return QuestBookAction.None; }
            return QuestBookAction.Close;
        }
        if (key == KeyCode.Tab)
        {
            if (page == Page.Daily) page = Page.Events;
            else if (page == Page.Events) Open();
            else if (page is Page.History or Page.Review) ShowDaily(game);
            else ShowHistory(game);
        }
        else if (key == (KeyCode)'J') ShowDaily(game);
        else if (key is KeyCode.Return or KeyCode.Space) return Confirm(game);
        else if (page == Page.Review && key == KeyCode.Right && StoryId > 0)
            return QuestBookAction.OpenStory;
        else if (page == Page.Active && key == (KeyCode)'D' && CanDispatch(game))
            return QuestBookAction.DispatchResidents;
        else if (page == Page.History)
        {
            if (key == KeyCode.Up) MoveRow(-1);
            if (key == KeyCode.Down) MoveRow(1);
            if (key == KeyCode.Prior) MoveRow(-Rows);
            if (key == KeyCode.Next) MoveRow(Rows);
        }
        return QuestBookAction.None;
    }

    private QuestBookAction Confirm(FarmGame game)
    {
        switch (page)
        {
            case Page.Active:
                if (game.CanClaimQuest) return QuestBookAction.Claim;
                if (CanDispatch(game)) return QuestBookAction.DispatchResidents;
                return game.ActiveQuest is {} quest && game.Level >= quest.TakeLevel ? QuestBookAction.Accept : QuestBookAction.Close;
            case Page.History: ReviewSelection(); break;
            case Page.Review: ShowHistory(game); break;
        }
        return QuestBookAction.None;
    }

    internal void ShowHistory(FarmGame game) { RefreshHistory(game); page = Page.History; }

    internal void ShowDaily(FarmGame game, DateTimeOffset? now = null)
    {
        shownTime = now ?? shownTime;
        page = Page.Daily;
        daily.Open(game, shownTime);
    }

    private void ReviewSelection()
    {
        if (completed.Length == 0) return;
        viewedId = completed[row].Id;
        page = Page.Review;
    }

    private void MoveRow(int delta) => row = Math.Clamp(row + delta, 0, Math.Max(0, completed.Length - 1));

    private static Rect HistoryStory(Rect row) => new(row.X + row.Width - 132, row.Y + 11, 112, 43);
    private static Rect HistoryRow(int index) => new(158, 187 + 79 * index, 708, 70);

    private static bool CanDispatch(FarmGame game) => !game.IsWorking && !game.CanClaimQuest &&
        game.ActiveQuest is { Action: "req_work", Objects.Count: 1 } work && game.Level >= work.TakeLevel;

    private static int ReadNumber(StoryQuest? quest, string name) =>
        quest != null && quest.Rules.TryGetValue(name, out string? value) && int.TryParse(value, out int n) ? n : 0;

    private static string RewardText(ManorHud hud, StoryQuest quest)
    {
        int exp = ReadNumber(quest, "rew_exp"), shells = ReadNumber(quest, "rew_potato");
        return shells > 0 ? hud.Format($"经验 {exp} · 超级贝壳 {shells}") : hud.Format($"经验 {exp}");
    }
}
