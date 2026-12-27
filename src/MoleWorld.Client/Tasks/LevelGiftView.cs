using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed class LevelGiftView
{
    // showWithParent uses half the screen minus half the board, plus 30 on the iPad.
    private const int Left = (1024 - 878) / 2 + 30, Top = (768 - 720) / 2, Bottom = Top + 720;
    private int selected;
    private bool keyboard;
    internal ManorLevelGift? LastClaimed { get; private set; }

    internal void Open() { selected = 0; keyboard = false; }
    private static int Center(int column) => Left + 160 + 165 * column;
    private static Rect Button(int column) => new(Center(column) - 54, Bottom - 180 - 22, 109, 45);

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, bool embedded = false)
    {
        if (!embedded) QuestBulletin.CenterLayer(g, content, false, false);
        g.DrawImage(content.Activities.Get("LevelGiftBackground"), Left, Top);
        CenterImage("LevelGiftTitle", Left + 439 - 26, Top + 70 + 37);
        int textY = Top + 202 - 42;
        foreach (string line in new[] { "升级就能领大礼包啦！", "只要达到以下指定等级，就能领取大礼包一份哦！", "礼包奖励丰厚，小摩尔们加油升级吧！" })
        {
            Label(line, Left + 439, textY, 25, Color.White);
            textY += 28;
        }
        for (int column = 0; column < 4; column++)
        {
            var gift = FarmGame.LevelGifts[game.FirstVisibleLevelGift + column];
            int x = Center(column), y = Bottom - 205;
            g.DrawImage(content.Activities.Get("LevelGiftCard"), x - 75, y - 234);
            CenterImage($"LevelGiftTier{gift.Level}", x, y - 246);
            Reward("QuestXp", gift.Experience, 0);
            Reward("HudGold", gift.Coins, 1);
            int jadeY = y - 100;
            content.DrawCoupon(g, gift.CouponId, new Rect(x - 45 - 24, jadeY - 26, 48, 52));
            Label($"X{gift.Coupons}", x + 5, jadeY - 13, 22, new Color(102, 0, 0));
            Reward("QuestShell", gift.Shells, 3);
            if (game.HasClaimedLevelGift(gift.Level)) CenterImage("LevelGiftDone", x, y - 78);
            if (game.CanClaimLevelGift(gift.Level))
            {
                Rect button = Button(column);
                g.DrawImage(content.Activities.Get("LevelGiftTake"), button.X, button.Y);
                if (keyboard && selected == column)
                {
                    g.Color = Color.White;
                    g.DrawRect(button);
                }
            }
            void Reward(string icon, int amount, int row)
            {
                int cy = y - 200 + 50 * row;
                CenterImage(icon, x - 45, cy);
                Label($"X{amount}", x + 5, cy - 13, 22, new Color(102, 0, 0));
            }
        }
        Label("每个礼包仅限领取一次。", Left + 439 - 26, Bottom - 113, 22, Color.White);

        void CenterImage(string id, int cx, int cy)
        {
            var image = content.Activities.Get(id);
            g.DrawImage(image, cx - image.Width / 2, cy - image.Height / 2);
        }
        void Label(string text, int cx, int top, int size, Color color) =>
            hud.Text(g, text, cx - hud.TextWidth(text, size) / 2, top, size, color);
    }

    internal object ControlState(FarmGame game) =>
        (game.FirstVisibleLevelGift, game.Level, Enumerable.Range(game.FirstVisibleLevelGift, 4)
            .Aggregate(0, (mask, i) => (mask << 1) | (game.CanClaimLevelGift(FarmGame.LevelGifts[i].Level) ? 1 : 0)));

    internal IEnumerable<QuestControl> Controls(FarmGame game)
    {
        for (int i = 0; i < 4; i++)
        {
            int column = i;
            var gift = FarmGame.LevelGifts[game.FirstVisibleLevelGift + i];
            if (!game.CanClaimLevelGift(gift.Level)) continue;
            yield return new(Button(column), game.FormatMessage($"领取 {gift.Level} 级礼包"), () =>
            {
                keyboard = false;
                return Claim(column, game) ? QuestBookAction.SaveGift : QuestBookAction.None;
            });
        }
    }

    internal bool Key(KeyCode key, FarmGame game)
    {
        keyboard = true;
        if (key == KeyCode.Left) selected = Math.Max(0, selected - 1);
        if (key == KeyCode.Right) selected = Math.Min(3, selected + 1);
        return key is KeyCode.Return or KeyCode.Space && Claim(selected, game);
    }

    private bool Claim(int column, FarmGame game)
    {
        int page = game.FirstVisibleLevelGift;
        var gift = FarmGame.LevelGifts[page + column];
        bool claimed = game.ClaimLevelGift(gift.Level);
        if (claimed) LastClaimed = gift;
        if (page != game.FirstVisibleLevelGift) selected = 0;
        return claimed;
    }
}
