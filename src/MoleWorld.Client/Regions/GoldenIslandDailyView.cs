using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Tasks;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private enum DailyPage { Offer, Skip, Receipt }
    private bool dailyOpen;
    private DailyPage dailyPage;
    private IslandDailyQuest? dailyReceipt;
    private int shownDay, shownQuest;

    internal void OpenIslandDaily()
    {
        dailyOpen = true;
        dailyPage = DailyPage.Offer;
        dailyReceipt = null;
        game.OpenDaily(Now());
        RememberDailyOffer();
    }

    private void RememberDailyOffer()
    {
        shownDay = game.State.DailyDay;
        shownQuest = game.CurrentDaily?.Id ?? 0;
    }

    private void DrawIslandDaily(DrawingContext g, ManorHud hud)
    {
        long now = Now();
        game.OpenDaily(now);
        if (game.State.DailyDay != shownDay) { dailyPage = DailyPage.Offer; dailyReceipt = null; }
        RememberDailyOffer();
        var quest = game.CurrentDaily;
        string face = "molele";
        if (dailyPage == DailyPage.Receipt && dailyReceipt is {} receipt)
        {
            QuestDialog.Draw(g, hud, content, face, "任务完成！", receipt.Complete,
                receipt.Gold > 0 ? content.Format($"摩尔豆 +{receipt.Gold}") : "", "", receipt.Xp);
            QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
            return;
        }
        if (dailyPage == DailyPage.Skip && quest != null)
        {
            QuestDialog.Draw(g, hud, content, face, "跳过这项委托？", quest.Title, "跳过后不会领取这项委托的奖励。", "");
            QuestDialog.Image(g, content, "QuestConfirm", DailyQuestView.Accept);
            QuestDialog.Image(g, content, "QuestLater", IpadUi.QuestLaterButton);
            return;
        }
        if (quest == null)
        {
            int count = System.Numerics.BitOperations.PopCount((uint)game.State.DailyClaims);
            QuestDialog.Draw(g, hud, content, face, "今天的黄金岛委托已结束", content.Format($"今日领取了 {count} 项奖励。"), "次日零点刷新", "");
            QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
            return;
        }
        bool ready = game.State.DailyAccepted && game.State.DailyProgress >= quest.Goal;
        string progress = ready ? "可领取奖励" : !game.State.DailyAccepted ?
            quest.Kind == "work" && game.AvailableStaff < quest.Targets[0] ? content.Format($"需要 {quest.Targets[0]} 位空闲岛民") : "" :
            quest.Kind == "work" ? content.Format($"居民 {TimeSpan.FromSeconds(Math.Max(0, game.State.DailyWorkReady - now)):c} 后归来") :
            content.Format($"剩余数量: x{quest.Goal - game.State.DailyProgress}");
        QuestDialog.Draw(g, hud, content, face, quest.Title, quest.Offer, quest.Tip, progress);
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
        if (dailyPage == DailyPage.Receipt) { dailyPage = DailyPage.Offer; dailyReceipt = null; }
        else if (dailyPage == DailyPage.Skip) { game.SkipDaily(shownDay, shownQuest, now); dailyPage = DailyPage.Offer; }
        else if (game.CurrentDaily is not {} quest) dailyOpen = false;
        else if (game.State.DailyDay != shownDay || quest.Id != shownQuest) return;
        else if (game.ClaimDaily(shownDay, shownQuest, now)) { dailyPage = DailyPage.Receipt; dailyReceipt = quest; }
        else if (game.State.DailyAccepted || game.AcceptDaily(shownDay, shownQuest, now)) dailyOpen = false;
        RememberDailyOffer();
    }

    private void AddDailyControls(Action<Rect, string, Action> add)
    {
        if (dailyPage == DailyPage.Skip)
        {
            add(QuestDialog.At(DailyQuestView.Accept, 122, 52), "跳过委托", DailyConfirm);
            add(QuestDialog.Later, "取消", () => dailyPage = DailyPage.Offer);
        }
        else if (dailyPage == DailyPage.Receipt || game.CurrentDaily == null ||
            game.State.DailyAccepted && game.State.DailyProgress >= game.CurrentDaily.Goal)
        {
            add(QuestDialog.Ok, "确定", DailyConfirm);
        }
        else if (!game.State.DailyAccepted && game.CurrentDaily.Kind == "work")
        {
            add(QuestDialog.At(DailyQuestView.WorkSend, 163, 52), "派遣", DailyConfirm);
            add(QuestDialog.At(DailyQuestView.WorkLater, 163, 52), "稍后", () => dailyOpen = false);
            add(QuestDialog.At(DailyQuestView.WorkSkip, 92, 39), "跳过", () => dailyPage = DailyPage.Skip);
        }
        else
        {
            add(QuestDialog.At(DailyQuestView.Accept, 122, 52), "接受委托", DailyConfirm);
            add(QuestDialog.At(DailyQuestView.Skip, 92, 39), "跳过", () => dailyPage = DailyPage.Skip);
        }
    }

    internal bool IslandDailyKey(KeyCode key)
    {
        if (!dailyOpen) return false;
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (dailyPage == DailyPage.Skip) dailyPage = DailyPage.Offer;
            else dailyOpen = false;
        }
        else if (key is KeyCode.Return or KeyCode.Space) DailyConfirm();
        else if (key == (KeyCode)'S' && dailyPage == DailyPage.Offer && game.CurrentDaily != null &&
            game.State.DailyProgress < game.CurrentDaily.Goal) dailyPage = DailyPage.Skip;
        return true;
    }
}
