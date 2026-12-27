using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed class EventQuestView(StoryJournal journal, ManorContent art)
{
    private static readonly Rect Primary = new(660, 526, 170, 52), ClubStory = new(637, 458, 183, 45);
    private bool detail;
    private ManorEvent series;
    private ResidentMessageBox? workPrompt;
    private EventWorkQuote? quotedWork;
    private bool needShells;
    internal ResidentMessageBox? Prompt => workPrompt ?? Festivals.Prompt;
    private bool calendar;
    private bool localCodeNotice;
    private readonly LevelGiftView gifts = new();
    internal ManorLevelGift? LastLevelGift => gifts.LastClaimed;
    internal bool GiftsOpen { get; private set; }
    internal bool ShowingBulletin => !detail && !calendar && !GiftsOpen;
    internal FestivalCalendarView Festivals { get; } = new(journal, art);

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now, bool mainVillage, bool embedded = false)
    {
        if (GiftsOpen) { gifts.Draw(g, hud, content, game); return; }
        if (calendar) { Festivals.Draw(g, hud, content, game, now, mainVillage); return; }
        bool whale = series == ManorEvent.Whale;
        var task = game.CurrentEventQuest(series);
        var entry = task == null ? null : journal.FindQuest(whale ? "time" : "vip", task.Id);
        string progress = game.EventAccepted(series) && task != null ? content.Format($"进度 {game.EventProgress(series)} / {task.Required}") : "";
        if (game.EventWorkRemaining(series) is > 0 and var remaining) progress = WorkRecallView.Remaining(game, remaining);
        if (detail)
        {
            bool ready = CanClaim(game);
            QuestDialog.Draw(g, hud, content, whale ? "yali" : "momo", ready ? "任务完成！" : entry?.Title ?? "任务完成！",
                (ready ? entry?.Completion : entry?.Offer) ?? "", ready ? "" : entry?.Hint ?? "",
                ready ? "" : progress, ready ? task!.Experience : 0, ready ? task!.Shells : 0);
            if (OffersDispatch(game))
            {
                QuestDialog.Image(g, content, "QuestDispatch", IpadUi.QuestSendButton);
                QuestDialog.Image(g, content, "QuestLater", IpadUi.QuestLaterButton);
            }
            else
            {
                QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
                if (game.QuoteEventWorkRecall(series, now) is {} work)
                    WorkRecallView.DrawPrice(g, content, work.Shells, IpadUi.QuestUseVipButton);
            }
            workPrompt?.Draw(g, hud, content);

            return;
        }
        QuestBulletin.Background(g, content, embedded: embedded);
        string[] names = ["白鲸驾到", "会员委托", "加勒比寻宝", "活动日历", "冲级大礼包"];
        for (int i = 0; i < (mainVillage ? names.Length : names.Length - 1); i++)
            QuestBulletin.Button(g, hud, content, i, names[i], !localCodeNotice && i == (whale ? 0 : 1));
        if (embedded) QuestBulletin.Button(g,hud,content,5,"庄园纪念礼",localCodeNotice);
        if (embedded && localCodeNotice)
        {
            hud.Text(g,"庄园纪念礼",567,180,IpadUi.QuestTopFontSize,ManorHud.Ink);
            hud.Text(g,content.Format($"本期纪念码  {FarmGame.LocalFestivalCode}"),519,263,IpadUi.QuestContentFontSize,ManorHud.Ink);
            hud.Wrap(g,"在活动兑换码页输入纪念码，可领取一丛小花丛。",new(519,307,333,74),IpadUi.QuestContentFontSize,ManorHud.Ink);
            hud.Text(g,game.UsedFestivalCode ? "本庄园已领取" : "每座庄园可领一次",519,381,IpadUi.QuestBottomFontSize,ManorHud.Brown);
            g.DrawImage(content.Picture("QuestJoinActivity"),Primary.X,Primary.Y);
            return;
        }
        string status = task == null ? "本期委托全部完成" : $"{task.Id} / 10";
        hud.Text(g, names[whale ? 0 : 1], 567, 180, IpadUi.QuestTopFontSize, ManorHud.Ink);
        hud.Text(g, status, 570, 228, IpadUi.QuestBottomFontSize, ManorHud.Brown);
        hud.Wrap(g, entry?.Hint ?? (CanPlaceWhale(game) ? "海昌白鲸宝宝已送到仓库，可摆放到庄园。" : ""), new(519, 263, 333, 118), IpadUi.QuestContentFontSize, ManorHud.Ink);
        hud.Wrap(g, progress.Length > 0 ? progress : whale ? content.Format($"{game.DailyDate.Month} 月活动") : "庄园 10 级开放", new(519, 373, 333, 30), IpadUi.QuestBottomFontSize, ManorHud.Brown);
        if (!whale && game.EventOpen(series)) QuestDialog.MenuLabel(g, hud, ClubStory, "读会员故事");
        if (whale && task != null && !game.EventOpen(series)) g.DrawImage(content.Picture("QuestJoinActivity"), Primary.X, Primary.Y);
        else QuestDialog.MenuLabel(g, hud, Primary, task == null && CanPlaceWhale(game) ? "摆放白鲸宝宝" : "查看委托");
    }

    private bool CanPlaceWhale(FarmGame game) => series == ManorEvent.Whale && game.GiftInventory.ContainsKey(FarmGame.WhiteWhaleId);
    internal object ControlState(FarmGame game) =>
        (detail, calendar, localCodeNotice, GiftsOpen, series, Festivals.Reading, Festivals.ControlState(game),
            workPrompt, game.EventWorkRemaining(series) > 0, game.CurrentEventQuest(series)?.Id, game.EventOpen(series), game.EventAccepted(series),
            GiftsOpen ? gifts.ControlState(game) : null);

    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Rect viewport, bool mainVillage, bool embedded)
    {
        if (workPrompt != null) yield break;
        if (GiftsOpen)
        {
            yield return QuestControl.Command(QuestBulletin.Back, "返回", () => GiftsOpen = false);
            foreach (var button in gifts.Controls(game)) yield return button;
            yield break;
        }
        if (calendar || Festivals.Reading)
        {
            if (!Festivals.Reading)
            {
                yield return new(QuestBulletin.Back, "关闭", () => QuestBookAction.Close);
                if (Festivals.HasPrevious) yield return QuestControl.Command(QuestBulletin.Previous, "上一页", Festivals.Previous);
                else yield return QuestControl.Command(QuestBulletin.Previous, "返回活动公告", () => calendar = false);
            }
            foreach (var button in Festivals.Controls(game, clock, viewport, mainVillage)) yield return button;
            yield break;
        }
        if (detail)
        {
            if (OffersDispatch(game))
            {
                yield return new(QuestDialog.Send, "派遣", () => Confirm(game, clock()));
                yield return new(QuestDialog.Later, "稍后", () => QuestBookAction.Close);
            }
            else
            {
                yield return new(QuestDialog.Ok, "确定", () => Confirm(game, clock()));
                if (game.QuoteEventWorkRecall(series, clock()) != null)
                    yield return QuestControl.Command(WorkRecallView.Button, "加速派遣", () => AskRecall(game, clock()));
            }
            yield break;
        }
        yield return new(QuestBulletin.Back, "关闭", () => QuestBookAction.Close);
        if (embedded)
            yield return QuestControl.Command(QuestBulletin.Row(5), "庄园纪念礼", () => localCodeNotice = true);
        else
            yield return new(QuestBulletin.Next, "签到日历", () => QuestBookAction.OpenSign);
        yield return QuestControl.Command(QuestBulletin.Row(0), "白鲸驾到", () => Select(ManorEvent.Whale));
        yield return QuestControl.Command(QuestBulletin.Row(1), "会员委托", () => Select(ManorEvent.Club));
        yield return new(QuestBulletin.Row(2), "加勒比寻宝", () => QuestBookAction.OpenCaribbean);
        yield return QuestControl.Command(QuestBulletin.Row(3), "活动日历", () => { Festivals.Open(mainVillage); calendar = true; });
        if (mainVillage)
            yield return QuestControl.Command(QuestBulletin.Row(4), "冲级大礼包", OpenGifts);
        if (!localCodeNotice && series == ManorEvent.Club && game.EventOpen(series))
            yield return QuestControl.Command(ClubStory, "读会员故事", () => Festivals.Read(3, game, clock(), mainVillage));
        yield return new(Primary, localCodeNotice ? "输入纪念码" : "查看委托",
            () => localCodeNotice ? QuestBookAction.OpenLocalCode : OpenAssignment(game, clock()));
    }

    private void AskRecall(FarmGame game, DateTimeOffset now)
    {
        if (game.QuoteEventWorkRecall(series, now) is not {} quote) return;
        quotedWork = quote;
        needShells = game.BonusCurrency < quote.Shells;
        workPrompt = WorkRecallView.Confirmation(art, quote.Shells, needShells);
    }

    internal QuestBookAction AnswerPrompt(bool accepted, FarmGame game, DateTimeOffset now)
    {
        if (workPrompt == null) return Festivals.AnswerPrompt(accepted, game, now);
        workPrompt = null;
        if (quotedWork is not {} offer) { Select(series); return QuestBookAction.None; }
        quotedWork = null;
        game.OpenDaily(now);
        if (accepted && game.QuoteEventWorkRecall(series, now) is {} current && offer.Covers(current))
        {
            if (needShells) return QuestBookAction.OpenShellStore;
            game.RecallEventWorkers(offer, now);
        }
        // Both finish handlers reopen the completed task. The next confirmation grants its reward.
        return CanClaim(game) ? QuestBookAction.None : QuestBookAction.Close;
    }

    private bool CanClaim(FarmGame game) => game.EventOpen(series) && game.EventAccepted(series) &&
        game.CurrentEventQuest(series) is {} task && game.EventProgress(series) >= task.Required;

    private bool OffersDispatch(FarmGame game) =>
        game.CurrentEventQuest(series)?.Action == "work" && game.EventOpen(series) && !game.EventAccepted(series);

    private QuestBookAction OpenAssignment(FarmGame game, DateTimeOffset now)
    {
        detail = true;
        if (!game.EventOpen(series) || game.CurrentEventQuest(series) == null)
            return Confirm(game, now);
        return QuestBookAction.None;
    }

    internal QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now, bool mainVillage)
    {
        if (workPrompt != null) return QuestBookAction.None;
        if (detail && key == (KeyCode)'D') { AskRecall(game, now); return QuestBookAction.None; }
        if (ShowingBulletin && localCodeNotice && key is KeyCode.Space or KeyCode.Return) return QuestBookAction.OpenLocalCode;
        if (GiftsOpen)
        {
            if (key is KeyCode.Escape or KeyCode.Back or KeyCode.Tab) GiftsOpen = false;
            else if (gifts.Key(key, game)) return QuestBookAction.SaveGift;
            return QuestBookAction.None;
        }
        if (mainVillage && !detail && !calendar && key == (KeyCode)'L') { OpenGifts(); return QuestBookAction.None; }
        if (key == (KeyCode)'C' || !calendar && key == KeyCode.Right && series == ManorEvent.Club) return QuestBookAction.OpenCaribbean;
        if (key == (KeyCode)'K' || !calendar && key == KeyCode.Down) { Festivals.Open(mainVillage); calendar = true; return QuestBookAction.None; }
        if (calendar)
        {
            if (key == KeyCode.Left && Festivals.HasPrevious) Festivals.Previous();
            else if (key == KeyCode.Left) Select(ManorEvent.Club);
            else Festivals.Key(key, game, now, mainVillage);
            return QuestBookAction.None;
        }
        if (key == KeyCode.Left) Select(ManorEvent.Whale);
        if (key == KeyCode.Right) Select(ManorEvent.Club);
        return key is KeyCode.Return or KeyCode.Space ? Confirm(game, now) : QuestBookAction.None;
    }

    internal void Open(bool club, bool showAssignment = false)
    {
        Select(club ? ManorEvent.Club : ManorEvent.Whale);
        detail = club || showAssignment;
    }

    internal void OpenGifts() { GiftsOpen = true; gifts.Open(); }
    private void Select(ManorEvent value)
    {
        localCodeNotice = GiftsOpen = calendar = detail = false;
        series = value;
        workPrompt = null;
        quotedWork = null;
    }
    private QuestBookAction Confirm(FarmGame game, DateTimeOffset now)
    {
        detail = true;
        var task = game.CurrentEventQuest(series);
        if (task == null)
        {
            if (CanPlaceWhale(game) && game.SelectConstruction(FarmGame.WhiteWhaleId)) return QuestBookAction.PlaceGift;
            Select(series);
        }
        else if (!game.EventOpen(series))
        {
            if (series == ManorEvent.Club) workPrompt = ResidentMessageBox.Notice("需要达到VIP 2级才能接受么么公主的VIP任务哦！");
            else game.EnrollWhaleEvent(now);
        }
        else if (!game.EventAccepted(series))
        {
            if (!game.StartEventQuest(series, now) && task.Action == "work" && game.AvailableResidentCount < task.Entity)
                return QuestBookAction.ResidentShortage;
        }
        else if (game.ClaimEventQuest(series, now)) Select(series);
        else return QuestBookAction.Close;

        return QuestBookAction.None;
    }
}
