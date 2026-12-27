using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using MoleWorld.Client.Tasks;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private bool dailyOpen;
    private DailyRequest? dailyRequest;
    private int shownDay, shownQuest;
    internal bool InIslandDaily => dailyOpen;

    internal void OpenIslandDaily()
    {
        dailyOpen = true;
        dailyRequest = null;
        game.OpenDaily(Now());
        RememberDailyOffer();
    }

    private void RememberDailyOffer()
    {
        shownDay = game.State.DailyDay;
        shownQuest = game.CurrentDaily?.Id ?? 0;
    }

    private bool DailyReady => game.State.DailyAccepted && game.CurrentDaily is { } job && game.State.DailyProgress >= job.Goal;

    private void DrawIslandDaily(DrawingContext g, ManorHud hud)
    {
        long now = Now();
        game.OpenDaily(now);
        if (game.State.DailyDay != shownDay) dailyRequest = null;
        RememberDailyOffer();
        if (dailyRequest != null)
        {
            ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
            dailyRequest.Box.Draw(g, hud, content);
            return;
        }
        var quest = game.CurrentDaily;
        const string face = "molele";
        if (quest == null)
        {
            int count = System.Numerics.BitOperations.PopCount((uint)game.State.DailyClaims);
            QuestDialog.Draw(g, hud, content, face, "今天的黄金岛委托已结束", content.Format($"今日领取了 {count} 项奖励。"), "次日零点刷新", "");
            QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
            return;
        }
        bool ready = DailyReady;
        bool running = game.State.DailyAccepted && !ready;
        int seconds = (int)Math.Clamp(game.State.DailyWorkReady - now, 0, quest.Count);
        string progress = !running ? "" : quest.Kind == "work"
            ? content.Format($"剩余{seconds/3600}小时{seconds/60%60}分{seconds%60}秒")
            : content.Format($"剩余数量: x{quest.Goal - game.State.DailyProgress}");
        QuestDialog.DrawDaily(g, hud, content, face, ready ? "任务完成！" : quest.Title,
            ready ? quest.Complete : quest.Offer, ready ? "" : quest.Tip, progress, DailyWorkQuote.SecondsLeft(now),
            running ? 0 : quest.Xp, running ? 0 : quest.Gold);
        if (game.DailyWork(now) is { } work) DailyQuestView.DrawWorkSpeed(g, content, work);
        if (ready) QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
        else if (quest.Kind == "work" && !game.State.DailyAccepted)
        {
            QuestDialog.Image(g, content, "QuestDispatch", DailyQuestView.WorkSend);
            QuestDialog.Image(g, content, "QuestLater", DailyQuestView.WorkLater);
            QuestDialog.Image(g, content, "QuestSkip", DailyQuestView.WorkSkip);
        }
        else
        {
            QuestDialog.Image(g, content, "QuestConfirm", DailyQuestView.Accept);
            QuestDialog.Image(g, content, "QuestSkip", DailyQuestView.Skip);
        }
    }

    private void DailyConfirm()
    {
        long now = Now();
        game.AdvanceTimers(now);
        if (game.CurrentDaily is not { } quest) { dailyOpen = false; return; }
        if (game.State.DailyDay != shownDay || quest.Id != shownQuest) return;
        playUi(37);
        if (DailyReady)
        {
            if (game.ClaimDaily(shownDay, shownQuest, now)) dailyOpen = false;
            return;
        }
        if (game.State.DailyAccepted)
        {
            dailyOpen = false;
            if (quest.Kind is "own" or "building" && quest.Targets.Length > 0)
                OpenIslandStoreItem(quest.Targets[0]);

            return;
        }
        if (quest.Kind == "work" && quest.Count >= DailyWorkQuote.SecondsLeft(now))
        {
            dailyRequest = DailyRequest.OutOfTime(shownDay, shownQuest);
            return;
        }
        if (game.AcceptDaily(shownDay, shownQuest, now)) dailyOpen = false;
        else if (quest.Kind == "work" && game.AvailableStaff < quest.Targets[0])
            dailyRequest = new(shownDay, shownQuest, DailyChoice.Notice, IslandStaffShortage());

    }

    private void AskDailySpeed()
    {
        if (game.DailyWork(Now()) is not { } quote) return;
        dailyRequest = DailyRequest.Speed(quote, game.State.Potatoes,
            content.Strings("IslandDispatchStrings")["USE_VIPGOLD_CONTENT"].Replace("%d", quote.Shells.ToString()));
    }

    private void AskDailySkip()
    {
        if (game.CurrentDaily == null || DailyReady) return;
        playUi(37);
        dailyRequest = DailyRequest.Skip(shownDay, shownQuest);
    }

    private void AnswerDaily(bool? answer)
    {
        if (answer is not bool accepted || dailyRequest is not { } request) return;
        dailyRequest = null;
        dailyOpen = false;
        playUi(accepted ? 37 : 38);
        if (!accepted) return;
        long now = Now();
        game.AdvanceTimers(now);
        if (game.State.DailyDay != request.Day || game.CurrentDaily?.Id != request.Id || DailyReady) return;
        switch (request.Choice)
        {
            case DailyChoice.Skip: game.SkipDaily(request.Day, request.Id, now); break;
            case DailyChoice.Shells:
                if (game.DailyWork(now) is { } current && request.Quote.Covers(current)) OpenIslandShellStore();
                break;
            case DailyChoice.Speed:
                int before = game.State.Potatoes;
                if (game.SpeedDailyWork(request.Quote, now))
                    PlayIslandOutput(camera + ViewportCenter, default, shells: before - game.State.Potatoes);
                break;
        }
    }

    private void AddDailyControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(dailyRequest?.Box, AnswerDaily, add)) return;
        if (game.CurrentDaily == null || DailyReady) add(QuestDialog.Ok, "确定", DailyConfirm);
        else if (!game.State.DailyAccepted && game.CurrentDaily.Kind == "work")
        {
            add(QuestDialog.At(DailyQuestView.WorkSend, 163, 52), "派遣", DailyConfirm);
            add(QuestDialog.At(DailyQuestView.WorkLater, 163, 52), "稍后", () => dailyOpen = false);
            add(QuestDialog.At(DailyQuestView.WorkSkip, 92, 39), "跳过", AskDailySkip);
        }
        else
        {
            if (game.DailyWork(Now()) != null) add(DailyQuestView.SpeedButton, "加速派遣", AskDailySpeed);
            add(QuestDialog.At(DailyQuestView.Accept, 122, 52), "确定", DailyConfirm);
            add(QuestDialog.At(DailyQuestView.Skip, 92, 39), "跳过", AskDailySkip);
        }
    }

    internal bool IslandDailyKey(KeyCode key)
    {
        if (!dailyOpen) return false;
        if (dailyRequest != null) AnswerDaily(dailyRequest.Box.Key(key));
        else if (key is KeyCode.Escape or KeyCode.Back) dailyOpen = false;
        else if (key is KeyCode.Return or KeyCode.Space) DailyConfirm();
        else if (key == (KeyCode)'S') AskDailySkip();
        else if (key == (KeyCode)'Q') AskDailySpeed();
        return true;
    }
}
