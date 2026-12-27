using System.Globalization;
using MoleWorld.Client.Residents;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.Input;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private ResidentMessageBox? onlineNotice;
    private int[] onlineCards = [];
    internal bool InOnlineRewards => onlineNotice != null || onlineCards.Length > 0;

    // share_scene_asprite action 2 begins with the 47 x 50 system gift. The menu
    // anchors its right edge at 85% of the viewport, 15 points from the top.
    internal Rect OnlineGiftButton => Around(controlsViewport.X + (int)MathF.Round(controlsViewport.Width * .85f - 47 / 2f - 49),
        controlsViewport.Y + 15 + 50 / 2, 49, 53);


    private void DrawOnlineGift(DrawingContext g)
    {
        var b = OnlineGiftButton;
        g.DrawImage(content.Picture("IslandOnlineGift"), b.X + 5, b.Y + 5, 39, 42);
    }

    private void OpenOnlineRewards()
    {
        if (!ShowingMap || IsPlacingOnIsland) return;
        LoadShipFrames();
        if (!game.CanUseOnlineRewards)
        {
            onlineNotice = ResidentMessageBox.Notice(shipStrings["NO_VIP_LEVEL_ONLINE"]);
            return;
        }
        playUi(34);
        onlineCards = game.OnlineCards();
    }

    private void CloseOnlineRewards()
    {
        playUi(38);
        onlineCards = [];
        onlineNotice = null;
    }

    private void ClaimOnlineCard(int id)
    {
        if (onlineNotice != null || !onlineCards.Contains(id) || !game.CanUseOnlineRewards || game.OnlineCount(id) == 0) return;
        if (!game.OnlineRewardReady)
        {
            onlineNotice = ResidentMessageBox.Notice(shipStrings["NO_ONLINE_TIME_WARNING"]);
            return;
        }
        if (!game.ClaimOnlineReward(id)) return;
        playUi(37);
        if (!game.OnlineRewardReady) CloseOnlineRewards();
    }

    private void AddOnlineControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(onlineNotice, _ => onlineNotice = null, add)) return;
        add(Around(778, 236, 69, 69), "关闭在线奖励", CloseOnlineRewards);
        for (int i = 0; i < onlineCards.Length; i++)
        {
            int id = onlineCards[i];
            if (game.OnlineCount(id) > 0)
                add(ShipCurrencyBounds(i), "领取在线奖励", () => ClaimOnlineCard(id));
        }
    }

    internal bool OnlineRewardKey(KeyCode key)
    {
        if (!InOnlineRewards) return false;
        if (onlineNotice != null)
        {
            if (onlineNotice.Key(key).HasValue) onlineNotice = null;
        }
        else if (key is KeyCode.Back or KeyCode.Escape) CloseOnlineRewards();
        else if (key is KeyCode.Return or KeyCode.Space)
            ClaimOnlineCard(onlineCards.FirstOrDefault(id => game.OnlineCount(id) > 0));
        return true;
    }

    private void DrawOnlineRewards(DrawingContext g, ManorHud hud)
    {
        g.PushState();
        g.ColorizeImages = false;
        if (onlineCards.Length != 0)
        {
            DrawIslandRewardBoard(g, hud, onlineCards, game.OnlineCount, null, online: true);
            if (!game.OnlineRewardReady)
            {
                string info = shipStrings["ONLINE_INFO"].Replace("%d", (game.OnlineLevel - 1).ToString(CultureInfo.InvariantCulture));
                string clockText = ManorApp.FormatRemainingTime(game.OnlineSecondsLeft, shipStrings["ONLINE_TIME_LEFT"]);
                int size = IpadUi.UiFontSize;
                while (size > 12 && hud.TextWidth(info, size) > 460) size--;
                CenterShipLabel(g, hud, info, 493, 238, size, Color.White);
                CenterShipLabel(g, hud, clockText, 512, 272, IpadUi.UiFontSize, Color.White);
            }
        }
        else ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
        onlineNotice?.Draw(g, hud, content);
        g.PopState();
    }
}
