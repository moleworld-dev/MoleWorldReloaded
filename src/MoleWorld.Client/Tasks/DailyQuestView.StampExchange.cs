using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed partial class DailyQuestView
{
    private static readonly Rect StampBack = new(779, 131, 108, 99);
    private ResidentMessageBox? stampMessage;
    private bool stampConfirm, stampKeyboard;
    private int stampRow;
    internal bool StampShelfOpen => page == Page.StampExchange;
    internal int StampGiftId { get; private set; }

    private void RefreshStampShelf(FarmGame game)
    {
        page = Page.StampExchange;
        stampRow = 0;
        lastDate = game.DailyDate;
        stampMessage = null;
        stampConfirm = stampKeyboard = false;
    }

    private static Rect StampCell(int row)
    {
        // SealExchangeLayer scales the 119 × 87 menu sprite and its children by 1.2.
        int cx = (int)Math.Round(78 + 868 * (.22 + row % 4 * .19));
        int cy = (int)Math.Round(108.5 + 551 * (.37 + row / 4 * .19));
        return new(cx - 71, cy - 52, 143, 104);
    }

    private void DrawStampShelf(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game)
    {
        QuestBulletin.CenterLayer(g, content, false, false);
        Center(g, content, "StampExchangeBoard", 512, 384);
        Center(g, content, "DailySignTitle", 512, 208);
        Center(g, content, "DailyFootprint", 165, 219);
        CenterLabel(g,hud,$"X{game.Footprints}",243,223,28,new(255,0,0));
        g.DrawImage(content.Picture("StampExchangeReturn"), StampBack.X, StampBack.Y);
        for (int row = 0; row < game.StampOfferCount; row++)
        {
            var offer = game.StampOfferAt(row);
            var cell = StampCell(row);
            var status = game.StampExchangeStatus(lastDate, row);
            g.DrawImage(content.Picture("StampExchangeSlot"), cell.X, cell.Y, cell.Width, cell.Height);
            content.Catalog.Icon(offer.ItemId)?.Fit(g, content, new(cell.X+9, cell.Y+6, 55, 58));
            CenterLabel(g, hud, $"X{offer.Quantity}", cell.X+94, cell.Y+37, 23, Color.Black);
            if (status == StampExchangeResult.Exchanged)
                CenterLabel(g,hud,"已领取",cell.X+72,cell.Y+81,19,Color.Black);
            else
            {
                CenterLabel(g,hud,"需要",cell.X+30,cell.Y+81,18,Color.Black);
                g.DrawImage(content.Picture("DailyFootprint"),cell.X+55,cell.Y+66,32,31);
                CenterLabel(g,hud,$"X{offer.Cost}",cell.X+108,cell.Y+81,20,Color.Black);
            }
            if (status != StampExchangeResult.Available)
                g.DrawImage(content.Picture("StampExchangeDisabled"),cell.X,cell.Y,cell.Width,cell.Height);
            if (stampKeyboard && row == stampRow)
            {
                g.SetColor(ManorHud.Brown); g.DrawRect(cell.X,cell.Y,cell.Width,cell.Height);
            }
        }
        CenterLabel(g,hud,"单机货架 · 每日更新，每格限领一次",512,528,18,ManorHud.Brown);
        CenterLabel(g,hud,"每天都来踩一踩，就能兑换丰厚的奖励哦！",512,609,22,Color.Black);
        stampMessage?.Draw(g,hud,content);
    }

    private static void CenterLabel(DrawingContext g, ManorHud hud, string text, int cx, int cy, int size, Color color) =>
        hud.Text(g,text,cx-hud.TextWidth(text,size)*.5f,cy-hud.LineHeight(size)*.5f,size,color);

    private void SelectStamp(FarmGame game, int row)
    {
        stampRow = row;
        var offer = game.StampOfferAt(row);
        string name = ManorCatalog.Default.FindItem(offer.ItemId)!.Name.Trim();
        var status = game.StampExchangeStatus(lastDate, row);
        stampConfirm = status == StampExchangeResult.Available;
        stampMessage = status switch
        {
            StampExchangeResult.Available => ResidentMessageBox.Confirm(game.FormatMessage($"确认要进行兑换吗？\n{offer.Cost}个脚印可换{name}×{offer.Quantity}。未摆放的礼品会保存在商店的“查看仓库”里。")),
            StampExchangeResult.Exchanged => ResidentMessageBox.Notice("今天已经领取过这份礼品了。未摆放的礼品可在商店中查看仓库。"),
            _ => ResidentMessageBox.Notice(game.FormatMessage($"兑换{name}需要{offer.Cost}个脚印，您现在有{game.Footprints}个。"))
        };
    }

    private QuestBookAction ResolveStamp(bool? answer, FarmGame game, DateTimeOffset now)
    {
        if (answer == null) return QuestBookAction.None;
        stampMessage = null;
        if (answer == true && stampConfirm && game.RedeemStampOffer(lastDate, stampRow, now))
        {
            StampGiftId = game.StampOfferAt(stampRow).ItemId;
            OpenCalendar(game);
            return QuestBookAction.PlaceStampGift;
        }
        stampConfirm = false;
        return QuestBookAction.None;
    }

    private bool SyncStampDate(FarmGame game, DateTimeOffset now)
    {
        game.OpenDaily(now);
        if (game.DailyDate == lastDate) return true;
        RefreshStampShelf(game);
        return false;
    }

    private IEnumerable<QuestControl> StampControls(FarmGame game, Func<DateTimeOffset> clock)
    {
        yield return new(QuestBulletin.Back, "关闭", () => QuestBookAction.Close);
        yield return QuestControl.Command(StampBack, "回到签到日历", () => OpenCalendar(game));
        for (int i = 0; i < game.StampOfferCount; i++)
        {
            int row = i;
            string label = ManorCatalog.Default.FindItem(game.StampOfferAt(row).ItemId)!.Name;
            yield return QuestControl.Command(StampCell(row), label, () =>
            {
                if (!SyncStampDate(game, clock())) return;
                stampKeyboard = false;
                SelectStamp(game, row);
            });
        }
    }

    internal QuestBookAction KeyStampShelf(KeyCode key, FarmGame game, DateTimeOffset now)
    {
        if (!SyncStampDate(game,now)) return QuestBookAction.None;
        stampKeyboard = true;
        if (stampMessage != null) return QuestBookAction.None;
        if (key is KeyCode.Back or KeyCode.Escape) OpenCalendar(game);
        else if (key is KeyCode.Return or KeyCode.Space) SelectStamp(game,stampRow);
        else
        {
            int delta = key switch { KeyCode.Left => -1, KeyCode.Right => 1, KeyCode.Up => -4, KeyCode.Down => 4, _ => 0 };
            stampRow = Math.Clamp(stampRow+delta,0,game.StampOfferCount-1);
        }
        return QuestBookAction.None;
    }
}
