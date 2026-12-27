using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private static readonly Rect WashRoomClose = new(945, 10, 69, 69),
        WashRoomStart = new(782, 632, 143, 49), WashRoomPractice = new(729, 644, 124, 72),
        WashRoomChallenge = new(875, 644, 124, 72);
    private IslandEditImage? washRoomBuilding;
    private ResidentMessageBox? washRoomPrompt;
    private bool washRoomChallengeFocused, washRoomNoShells;
    internal bool InWashRoomBuilding => washRoomBuilding.HasValue;
    internal Action<IslandEditTarget, bool>? RequestWashRoom { get; init; }
    internal Action<string>? PlayDecorSound { get; init; }

    private void OpenWashRoomBuilding(IslandEditImage image)
    {
        game.Cancel();
        follow = false;
        washRoomChallengeFocused = false;
        washRoomBuilding = image;
    }

    private void CloseWashRoomBuilding()
    {
        washRoomBuilding = null;
        washRoomPrompt = null;
        playUi(38);
    }

    private Rect? WashRoomFlag(long now)
    {
        if (game.BeachWashRoom is not {} room || game.WashRoomRemaining(now) != 0) return null;
        var body = DecorImage(room.Id, room.Site, room.Flipped).Bounds(room.Site, room.Flipped);
        var icon = content.Picture("ProductionFlag");
        float bob = (float)(1 - Math.Abs(animation % 2.4 / 1.2 - 1));
        return new((int)MathF.Round(body.X + (body.Width - icon.Width) * .5f - camera.X),
            (int)MathF.Round(body.Y + body.Height * .32f - camera.Y - 35 * bob) - icon.Height, icon.Width, icon.Height);
    }

    internal Rect? BeachWashRoomFlagBounds => WashRoomFlag(Now());

    private void DrawWashRoomFlag(DrawingContext g, long now)
    {
        if (IsPlacingOnIsland || WashRoomFlag(now) is not {} flag || !flag.Intersects(Viewport)) return;
        g.DrawImage(content.Picture("ProductionFlag"), flag.X, flag.Y);
        var mark = content.Picture("WashroomGameIcon");
        g.DrawImage(mark, flag.X + (flag.Width - mark.Width) / 2,
            flag.Y + (int)(flag.Height * .4f - mark.Height * .5f));
    }

    private bool TapWashRoomFlag(Vector2 click, long now)
    {
        if (WashRoomFlag(now) is not {} bounds || !ManorHud.Inside(bounds, click) || game.BeachWashRoom is not {} room)
            return false;
        StartIslandWashRoom(new(room.Id, room.Site), false);
        return true;
    }

    private void StartIslandWashRoom(IslandEditTarget target, bool practice)
    {
        game.Cancel();
        washRoomBuilding = null;
        washRoomPrompt = null;
        playUi(37);
        RequestWashRoom?.Invoke(target, practice);
    }

    private void SelectWashRoom(bool challenge)
    {
        if (washRoomBuilding is not {} building) return;
        if (game.WashRoomRemaining(Now()) == 0) StartIslandWashRoom(building.Target, false);
        else if (!challenge) StartIslandWashRoom(building.Target, true);
        else
        {
            playUi(37);
            washRoomNoShells = game.State.Potatoes < 1;
            washRoomPrompt = ManorApp.ArcadeReplayPrompt(content, washRoomNoShells);
        }
    }

    private void AnswerWashRoomPrompt(bool? answer)
    {
        if (answer == null) return;
        washRoomPrompt = null;
        if (!answer.Value) { playUi(38); return; }
        if (washRoomBuilding is not {} building) return;
        if (washRoomNoShells)
        {
            washRoomBuilding = null;
            playUi(37);
            OpenIslandShellStore();
        }
        else if (game.WashRoomRemaining(Now()) == 0 || game.ResetWashRoom(Now()))
            StartIslandWashRoom(building.Target, false);
    }

    internal bool WashRoomBuildingKey(KeyCode key)
    {
        if (!InWashRoomBuilding) return false;
        if (washRoomPrompt != null) AnswerWashRoomPrompt(washRoomPrompt.Key(key));
        else if (key is KeyCode.Back or KeyCode.Escape) CloseWashRoomBuilding();
        else if (key is KeyCode.Left or KeyCode.Right or KeyCode.Tab)
            washRoomChallengeFocused = key == KeyCode.Tab ? !washRoomChallengeFocused : key == KeyCode.Right;
        else if (key is KeyCode.Return or KeyCode.Space) SelectWashRoom(washRoomChallengeFocused);
        return true;
    }

    private void AddWashRoomControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(washRoomPrompt, AnswerWashRoomPrompt, add)) return;
        add = AddSidePanelControls(add, ShopLeft, "返回岛上", CloseWashRoomBuilding);
        add(WashRoomClose, "关闭沙滩 WC", CloseWashRoomBuilding);
        if (game.WashRoomRemaining(Now()) == 0)
            add(WashRoomStart, "开始游戏", () => SelectWashRoom(false));
        else
        {
            add(WashRoomPractice, "练习", () => SelectWashRoom(false));
            add(WashRoomChallenge, "挑战", () => SelectWashRoom(true));
        }
    }

    private void DrawWashRoomBuilding(DrawingContext g, ManorHud hud, long now)
    {
        var building = washRoomBuilding!.Value;
        var decor = game.Decor(building.Target.Id);
        int remaining = game.WashRoomRemaining(now);
        BeginSidePanel(g, 697);
        g.DrawImage(content.Picture("FieldEdge"), ShopLeft, 0);
        g.DrawImage(content.Picture("FieldInfo"), 721, 50);
        ShopLabel(g, hud, decor.Name, 854, 66, ShopCream, 20);
        var preview = content.Picture(decor.Art);
        g.DrawImage(preview, 854 - preview.Width / 2, 234 - preview.Height / 2);
        hud.Wrap(g, "每12个小时可以通过该建筑玩一次奖励游戏。", new(732, 391, 245, 91), 20, ShopCream);
        if (remaining == 0)
        {
            g.DrawImage(content.Picture("ArcadeRoomReady"), WashRoomStart.X, WashRoomStart.Y);
            var title = content.Picture("WashRoomTitle");
            g.DrawImage(title, new Rect(854 - title.Width / 4, 657 - title.Height / 4, title.Width / 2, title.Height / 2),
                new Rect(0, 0, title.Width, title.Height));
        }
        else
        {
            ShopLabel(g, hud, content.Format($"奖励游戏　{game.Remaining(remaining)}"), 854, 598, ShopCream, 19);
            g.DrawImage(content.Picture("ArcadeRoomPractice"), WashRoomPractice.X, WashRoomPractice.Y);
            g.DrawImage(content.Picture("ArcadeRoomReward"), WashRoomChallenge.X, WashRoomChallenge.Y);
            if (washRoomChallengeFocused)
            {
                g.Color = ManorHud.Cream;
                g.DrawRect(WashRoomChallenge.X - 2, WashRoomChallenge.Y - 2, WashRoomChallenge.Width + 4, WashRoomChallenge.Height + 4);
            }
        }
        g.DrawImage(content.Picture("FieldClose"), WashRoomClose.X, WashRoomClose.Y);
        g.PopState();
        if (washRoomPrompt != null)
        {
            ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
            washRoomPrompt.Draw(g, hud, content);
        }
    }

    internal IslandShopYield? FinishWashRoomRound(IslandEditTarget target, bool practice, int xp, int coins)
    {
        var result = game.FinishWashRoomRound(target, practice, xp, coins, Now());
        if (result is { } reward && (reward.Gold > 0 || reward.Xp > 0))
            PlayIslandOutput(target.Site.Center, reward);
        return result;
    }
}
