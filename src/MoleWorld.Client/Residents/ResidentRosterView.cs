using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Client.Tasks;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed class ResidentRosterView(StoryJournal journal, Action openRecruitment, Action<QuestBookAction> mainQuestAction, WorkRecallView recall)
{
    private enum Page { Ledger, History, Work, Report }
    private readonly StoryQuest[] assignments = journal.Quests.Where(q => q.Series == "farm" && q.Rules.ContainsKey("req_work")).ToArray();
    private static readonly Color Ink = new(103, 53, 26);
    private Page page;
    private int selection, historyStart;
    private StoryQuest? report;
    private int rememberedQuest = -1;
    private StoryQuest[] completed = [];

    internal void Open()
    {
        page = Page.Ledger;
        selection = historyStart = 0;
        report = null;
        recall.Reset();
    }

    private void RefreshHistory(FarmGame game)
    {
        if (rememberedQuest == game.ActiveQuestId) return;
        completed = assignments.Where(q => game.IsQuestCompleted(q.Id)).Reverse().ToArray();
        rememberedQuest = game.ActiveQuestId;
    }

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        if (page is Page.Work or Page.Report)
        {
            var quest = page == Page.Report ? report : journal.FindQuest("farm", game.ActiveQuestId);
            if (quest != null)
            {
                bool receipt = page == Page.Report || game.CanClaimQuest;
                int Reward(string key) => int.TryParse(quest.Rules.GetValueOrDefault(key), out var n) ? n : 0;
                string progress = !receipt && game.QuoteWorkRecall(now) is {} quote ? WorkRecallView.Remaining(game, quote.RemainingSeconds) :
                    !receipt && game.ActiveQuest is {} job && game.Level < job.TakeLevel ? content.Format($"庄园 {job.TakeLevel} 级开放") : "";
                QuestDialog.Draw(g, hud, content, string.IsNullOrWhiteSpace(quest.Speaker) ? "puti" : quest.Speaker,
                    receipt ? "任务完成！" : quest.Title, receipt ? quest.Completion : quest.Offer,
                    receipt ? "" : quest.Hint, progress, progress.Length == 0 ? Reward("rew_exp") : 0,
                    progress.Length == 0 ? Reward("rew_potato") : 0, redShellCount: true);
                if (!receipt && CanSend(game))
                {
                    QuestDialog.Image(g, content, "QuestDispatch", IpadUi.QuestSendButton);
                    QuestDialog.Image(g, content, "QuestLater", IpadUi.QuestLaterButton);
                }
                else QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
                if (page == Page.Work) recall.Draw(g,hud,game,now);
            }
        }
        else
        {
            // Offline records use the activity book's unlettered spread. The native quest stays unobstructed.
            RefreshHistory(game);
            QuestBulletin.Background(g, content, previous: page == Page.History && historyStart > 0,
                next: page == Page.History && historyStart + 4 < completed.Length);
            hud.Text(g, "居民工作簿", 176, 163, 26, Ink);
            if (page == Page.Ledger)
            {
                string[] rows = ["当前派遣", "招募摩尔", "工作记录"];
                for (int i = 0; i < rows.Length; i++) QuestBulletin.Button(g, hud, content, i + 1, rows[i], selection == i);
                hud.Text(g, content.Format($"空闲摩尔　{game.AvailableResidentCount} / {game.ResidentCount}"), 501, 243, 24, Ink);
                hud.Text(g, content.Format($"住宅居民　{game.HousedResidentCount}"), 501, 301, 21, Ink);
                hud.Text(g, content.Format($"额外招募　{game.RecruitedResidentCount}"), 501, 352, 21, Ink);
                if (game.ActiveQuest?.Action != "req_work")
                    hud.Text(g, "目前没有派遣任务", 524, 529, 21, Ink);
            }
            else
            {
                int count = Math.Min(4, completed.Length - historyStart);
                for (int i = 0; i < count; i++)
                    QuestBulletin.Button(g, hud, content, i + 1, content.Format($"第 {completed[historyStart + i].Id} 项派遣"), selection == i);
                if (completed.Length == 0) hud.Text(g, "还没有完成的派遣", 511, 276, 23, Ink);
                else
                {
                    var selected = completed[historyStart + selection];
                    hud.Wrap(g, selected.Title.Trim(), new(518, 220, 286, 68), 24, Ink);
                    hud.Wrap(g, selected.Completion.Trim(), new(518, 295, 281, 128), 20, Ink);
                }
            }
        }
    }

    private static bool CanSend(FarmGame game) => game.ActiveQuest is { Action: "req_work" } job &&
        !game.IsWorking && !game.CanClaimQuest && game.Level >= job.TakeLevel;

    internal int ControlRevision(FarmGame game, DateTimeOffset now) =>
        HashCode.Combine(page, historyStart, game.ActiveQuestId, CanSend(game), game.QuoteWorkRecall(now) != null);

    internal void AddControls(FarmGame game, Func<DateTimeOffset> clock, Action<Rect, string, Func<bool>> add)
    {
        if (page is Page.Work or Page.Report)
        {
            if (page == Page.Work && CanSend(game))
            {
                add(QuestDialog.Send, "派遣", () => DoWork(game));
                add(QuestDialog.Later, "稍后", () => true);
            }
            else add(QuestDialog.Ok, "确定", () => DoWork(game));
            if (page == Page.Work && game.QuoteWorkRecall(clock()) != null)
                add(WorkRecallView.Button, "召回", () => { recall.Open(game, clock()); return false; });
            return;
        }
        add(QuestBulletin.Back, "返回", Back);
        RefreshHistory(game);
        if (page == Page.History)
        {
            if (historyStart > 0)
                add(QuestBulletin.Previous, "上一页", () => { MovePage(-1); return false; });
            if (historyStart + 4 < completed.Length)
                add(QuestBulletin.Next, "下一页", () => { MovePage(1); return false; });
        }
        string[] ledgerLabels = ["当前派遣", "招募摩尔", "工作记录"];
        int count = page == Page.Ledger ? 3 : Math.Min(4, completed.Length - historyStart);
        for (int i = 0; i < count; i++)
        {
            int row = i;
            string name = page == Page.Ledger ? ledgerLabels[i] : game.FormatMessage($"第 {completed[historyStart + i].Id} 项派遣");
            add(QuestBulletin.Row(i + 1), name, () => { selection = row; Select(game); return false; });
        }
    }

    internal bool TapRecall(Vector2 p, FarmGame game, DateTimeOffset now) =>
        page == Page.Work && recall.Tap(p, game, now) && recall.ReturnToManor;

    internal bool Key(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (page == Page.Work && recall.Key(key,game,now)) return recall.ReturnToManor;
        if (key is KeyCode.Escape or KeyCode.Back) return Back();
        if (page is Page.Work or Page.Report)
        {
            if (key == KeyCode.Tab) { page = Page.Ledger; selection = 0; return false; }
            if (key is KeyCode.Return or KeyCode.Space) return DoWork(game);
        }
        else
        {
            if (key == (KeyCode)'R') { openRecruitment(); return false; }
            if (key is KeyCode.Up or KeyCode.Down)
            {
                int last = page == Page.Ledger ? 2 : Math.Min(3, completed.Length - historyStart - 1);
                selection = Math.Clamp(selection + (key == KeyCode.Down ? 1 : -1), 0, Math.Max(0, last));
            }
            if (key is KeyCode.Right or KeyCode.Left && page == Page.History) MovePage(key == KeyCode.Right ? 1 : -1);
            if (key == KeyCode.Tab) { page = page == Page.History ? Page.Ledger : Page.History; selection = historyStart = 0; RefreshHistory(game); }
            if (key is KeyCode.Return or KeyCode.Space) Select(game);
        }
        return false;
    }

    private bool DoWork(FarmGame game)
    {
        if (page == Page.Report) { page = Page.History; selection = historyStart = 0; RefreshHistory(game); return false; }
        if (game.CanClaimQuest)
        {
            mainQuestAction(QuestBookAction.Claim);
            return false;
        }
        if (!CanSend(game)) return true;
        mainQuestAction(QuestBookAction.DispatchResidents);
        return false;
    }

    private void Select(FarmGame game)
    {
        if (page == Page.History)
        {
            if (historyStart + selection < completed.Length) { report = completed[historyStart + selection]; page = Page.Report; }
        }
        else if (selection == 0 && game.ActiveQuest?.Action == "req_work") page = Page.Work;
        else if (selection == 1) openRecruitment();
        else if (selection == 2) { page = Page.History; selection = historyStart = 0; RefreshHistory(game); }
    }

    private bool Back()
    {
        if (page == Page.Ledger) return true;
        page = page == Page.Report ? Page.History : Page.Ledger;
        selection = historyStart = 0;
        return false;
    }

    private void MovePage(int direction)
    {
        int start = historyStart + direction * 4;
        if (start < 0 || start >= completed.Length) return;
        historyStart = start;
        selection = 0;
    }
}
