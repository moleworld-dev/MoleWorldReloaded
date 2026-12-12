using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Story;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed class EventQuestView(StoryJournal journal)
{
    private static readonly Rect Primary = new(660, 526, 170, 52), ClubStory = new(637, 458, 183, 45);
    private bool detail;
    private ManorEvent series;
    private string receipt = "";
    private EventQuest? claimed;
    private bool calendar;
    private bool localCodeNotice;
    private readonly LevelGiftView gifts = new();
    internal ManorLevelGift? LastLevelGift => gifts.LastClaimed;
    internal bool GiftsOpen { get; private set; }
    internal bool ShowingBulletin => !detail && !calendar && !GiftsOpen;
    internal FestivalCalendarView Festivals { get; } = new(journal);

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now, bool mainVillage, bool embedded = false)
    {
        if (GiftsOpen) { gifts.Draw(g, hud, content, game); return; }
        if (calendar) { Festivals.Draw(g, hud, content, game, now); return; }
        bool whale = series == ManorEvent.Whale;
        var task = game.CurrentEventQuest(series);
        var entry = task == null ? null : journal.FindQuest(whale ? "time" : "vip", task.Id);
        string progress = game.EventAccepted(series) && task != null ? content.Format($"进度 {game.EventProgress(series)} / {task.Required}") : "";
        if (game.EventWorkRemaining(series) is > 0 and var remaining) progress = content.Format($"居民 {TimeSpan.FromSeconds(remaining):c} 后归来");
        if (detail)
        {
            QuestDialog.Draw(g, hud, content, whale ? "yali" : "momo", claimed != null ? "任务完成！" : entry?.Title ?? "任务完成！",
                receipt.Length > 0 ? receipt : entry?.Offer ?? "", claimed != null ? "" : entry?.Hint ?? "",
                claimed != null ? "" : progress, claimed?.Experience ?? 0, claimed?.Shells ?? 0);
            if (claimed == null && task?.Action == "work" && game.EventOpen(series) && !game.EventAccepted(series))
            {
                QuestDialog.Image(g, content, "QuestDispatch", IpadUi.QuestSendButton);
                QuestDialog.Image(g, content, "QuestLater", IpadUi.QuestLaterButton);
            }
            else QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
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
        hud.Wrap(g, entry?.Hint ?? receipt, new(519, 263, 333, 118), IpadUi.QuestContentFontSize, ManorHud.Ink);
        hud.Wrap(g, progress.Length > 0 ? progress : whale ? content.Format($"{game.DailyDate.Month} 月活动") : "庄园 10 级开放", new(519, 373, 333, 30), IpadUi.QuestBottomFontSize, ManorHud.Brown);
        if (!whale && game.EventOpen(series)) QuestDialog.MenuLabel(g, hud, ClubStory, "读会员故事");
        if (whale && task != null && !game.EventOpen(series)) g.DrawImage(content.Picture("QuestJoinActivity"), Primary.X, Primary.Y);
        else QuestDialog.MenuLabel(g, hud, Primary, task == null && CanPlaceWhale(game) ? "摆放白鲸宝宝" : "查看委托");
    }

    private bool CanPlaceWhale(FarmGame game) => series == ManorEvent.Whale && game.GiftInventory.ContainsKey(FarmGame.WhiteWhaleId);
    internal object ControlState(FarmGame game) =>
        (detail, calendar, localCodeNotice, GiftsOpen, series, Festivals.Reading, Festivals.SpringArchiveState,
            claimed != null, game.CurrentEventQuest(series)?.Id, game.EventOpen(series), game.EventAccepted(series),
            GiftsOpen ? gifts.ControlState(game) : null);

    internal IEnumerable<QuestControl> Controls(FarmGame game, Func<DateTimeOffset> clock, Rect viewport, bool mainVillage, bool embedded)
    {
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
                yield return QuestControl.Command(QuestBulletin.Previous, "返回活动公告", () => calendar = false);
            }
            foreach (var button in Festivals.Controls(game, clock, viewport)) yield return button;
            yield break;
        }
        if (detail)
        {
            if (OffersDispatch(game))
            {
                yield return new(QuestDialog.Send, "派遣", () => Confirm(game, clock()));
                yield return new(QuestDialog.Later, "稍后", () => QuestBookAction.Close);
            }
            else yield return new(QuestDialog.Ok, "确定", () => Confirm(game, clock()));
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
        yield return QuestControl.Command(QuestBulletin.Row(3), "活动日历", () => calendar = true);
        if (mainVillage)
            yield return QuestControl.Command(QuestBulletin.Row(4), "冲级大礼包", OpenGifts);
        if (!localCodeNotice && series == ManorEvent.Club && game.EventOpen(series))
            yield return QuestControl.Command(ClubStory, "读会员故事", () => Festivals.Read(3, game, clock()));
        yield return new(Primary, localCodeNotice ? "输入纪念码" : "查看委托",
            () => localCodeNotice ? QuestBookAction.OpenLocalCode : OpenAssignment(game, clock()));
    }

    private bool OffersDispatch(FarmGame game) =>
        claimed == null && game.CurrentEventQuest(series)?.Action == "work" && game.EventOpen(series) && !game.EventAccepted(series);

    private QuestBookAction OpenAssignment(FarmGame game, DateTimeOffset now)
    {
        detail = true;
        if (series == ManorEvent.Whale && !game.EventOpen(series) || game.CurrentEventQuest(series) == null)
            return Confirm(game, now);
        return QuestBookAction.None;
    }

    internal QuestBookAction Key(KeyCode key, FarmGame game, DateTimeOffset now, bool mainVillage)
    {
        if (ShowingBulletin && localCodeNotice && key is KeyCode.Space or KeyCode.Return) return QuestBookAction.OpenLocalCode;
        if (GiftsOpen)
        {
            if (key is KeyCode.Escape or KeyCode.Back or KeyCode.Tab) GiftsOpen = false;
            else if (gifts.Key(key, game)) return QuestBookAction.SaveGift;
            return QuestBookAction.None;
        }
        if (mainVillage && !detail && !calendar && key == (KeyCode)'L') { OpenGifts(); return QuestBookAction.None; }
        if (key == (KeyCode)'C' || !calendar && key == KeyCode.Right && series == ManorEvent.Club) return QuestBookAction.OpenCaribbean;
        if (key == (KeyCode)'K' || !calendar && key == KeyCode.Down) { calendar = true; return QuestBookAction.None; }
        if (calendar)
        {
            if (key == KeyCode.Left) Select(ManorEvent.Club);
            else Festivals.Key(key, game, now);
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
    private void Select(ManorEvent value) { localCodeNotice = GiftsOpen = calendar = detail = false; series = value; receipt = ""; claimed = null; }
    private QuestBookAction Confirm(FarmGame game, DateTimeOffset now)
    {
        detail = true;
        if (claimed != null) { Select(series); return QuestBookAction.None; }
        var task = game.CurrentEventQuest(series);
        if (task == null)
        {
            if (CanPlaceWhale(game) && game.SelectConstruction(FarmGame.WhiteWhaleId)) return QuestBookAction.PlaceGift;
            if (series == ManorEvent.Club) Select(series);
            return QuestBookAction.None;
        }
        if (!game.EventOpen(series))
        {
            if (series == ManorEvent.Club) { Select(series); return QuestBookAction.None; }
            if (series == ManorEvent.Whale && game.EnrollWhaleEvent(now)) receipt = "";
        }
        else if (!game.EventAccepted(series))
            receipt = game.StartEventQuest(series, now) ? "" : game.FormatMessage($"需要 {task.Entity} 位空闲居民");
        else if (game.ClaimEventQuest(series, now))
        {
            claimed = task;
            receipt = journal.FindQuest(series == ManorEvent.Whale ? "time" : "vip", task.Id)!.Completion;
            if (CanPlaceWhale(game)) receipt = "海昌白鲸宝宝已送到仓库，可摆放到庄园。";
        }
        else return QuestBookAction.Close;
        return QuestBookAction.None;
    }
}
