using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum TowerPage { Status, Harvest, Rewards, Expiry }
    private TowerPage towerPage;
    private ASpriteSheet? towerActor;
    private ResidentMessageBox? towerDialog;
    private double towerHarvestStart;
    private static readonly Color TowerCream = new(255,255,204), TowerInk = new(102,0,0);

    internal bool InWaterTower => page == Page.WaterTower;
    internal bool WaterTowerRewardOpen => InWaterTower && towerPage == TowerPage.Rewards;
    internal bool WaterTowerAnimating => InWaterTower && towerPage == TowerPage.Harvest;

    private ASpriteSheet TowerActor()
    {
        if (towerActor == null)
        {
            using var source = new MemoryStream(content.Data("WaterTowerActorMotion"), false);
            towerActor = ASpriteSheet.Load(source, content.Picture("WaterTowerActor"));
        }
        return towerActor;
    }

    private string TowerText(string key) => content.Strings("WaterTowerText")[key];

    private static int TowerStage(WaterTowerStatus tower) => Math.Min(4, tower.Water / 2);

    private void DrawWaterTowerBody(DrawingContext g, Rect screen, bool mirrored)
    {
        // The retail tower's 103x163 first frame starts at (-63,-182) from the ASprite origin.
        int originX = screen.X + (mirrored ? screen.Width - 63 : 63);
        TowerActor().Draw(g, WaterTowerAnimating ? 5 : TowerStage(Game.GetWaterTower(CurrentTime)),
            WaterTowerAnimating ? animationTime - towerHarvestStart : animationTime,
            originX, screen.Y + 182, 1, mirrored, !WaterTowerAnimating);
    }

    private Rect TowerBodyBounds(Tile site)
    {
        var foot = ToScreen(site) + new Vector2(0, scene.TileHeight * .5f);
        return new((int)MathF.Round(foot.X - 51.5f), (int)MathF.Round(foot.Y - 163), 103, 163);
    }

    private static bool WaterTowerHasPrompt(Tile site, WaterTowerStatus tower) =>
        tower.Site == site && (tower.Ready || tower.Expired && !tower.ExpirationAcknowledged);

    internal Rect? WaterTowerFlagAt(Tile site)
    {
        if (editing || stockOpen || WaterTowerAnimating || Game.GetLand(site) != LandStage.Ready) return null;
        var tower = Game.GetWaterTower(CurrentTime);
        if (!WaterTowerHasPrompt(site, tower)) return null;
        Rect body = TowerBodyBounds(site);
        // NpcPrompt is anchored 163 + 15 pixels above the ASprite origin (182 below the static frame's top).
        var flag = content.Picture(tower.Ready ? "WaterTower_lelegift" : "WaterTower_npcalarm");
        return ObjectPromptBounds(site, new Vector2(body.X + (Game.IsFlipped(site) ? 40 : 63), body.Y + 4), flag, MapPromptKind.Tower);
    }

    private void DrawWaterTowerFlag(DrawingContext g, Tile site)
    {
        if (WaterTowerFlagAt(site) is not {} r) return;
        string flag = Game.GetWaterTower(CurrentTime).Ready ? "lelegift" : "npcalarm";
        g.DrawImage(content.Picture("WaterTower_" + flag), r.X, r.Y);
    }

    private Tile? PickWaterTower(Vector2 point)
    {
        if (Game.GetWaterTower(CurrentTime).Site is not {} site || Game.GetLand(site) != LandStage.Ready) return null;
        if (WaterTowerFlagAt(site) is {} flag && ManorHud.Inside(flag, point)) return site;
        return ManorHud.Inside(TowerBodyBounds(site), point) ? site : null;
    }

    private bool TryUseWaterTower(Tile site)
    {
        if (Game.GetStructureId(site) != FarmGame.WaterTowerId || Game.GetLand(site) != LandStage.Ready) return false;
        var status = Game.GetWaterTower(CurrentTime);
        if (status.Site != site || status.ExpirationAcknowledged) return true;
        selected = null;
        page = Page.WaterTower;
        towerDialog = null;
        if (status.Rewards.Count > 0) towerPage = TowerPage.Rewards;
        else if (status.Expired)
        {
            towerPage = TowerPage.Expiry;
            towerDialog = ResidentMessageBox.Notice(TowerText("WATER_TOWER_EXPIRE"), 1.2f);
        }
        else if (status.Ready) StartTowerHarvest();
        else towerPage = TowerPage.Status;
        return true;
    }

    private void StartTowerHarvest()
    {
        if (!Game.OpenWaterTowerRewards(CurrentTime)) { CloseWaterTower(); return; }
        SaveProgress();
        PlayFarmSound(32);
        towerHarvestStart = animationTime;
        towerPage = TowerPage.Harvest;
    }

    private void UpdateWaterTower()
    {
        if (WaterTowerAnimating && animationTime - towerHarvestStart >= TowerActor().DurationSeconds(5))
            towerPage = TowerPage.Rewards;
    }

    private void CloseWaterTower()
    {
        towerDialog = null;
        page = Page.Manor;
        selected = null;
    }

    private void ConfirmTowerPrizes()
    {
        var rewards = Game.GetWaterTower(CurrentTime).Rewards;
        int gift = rewards.FirstOrDefault(r => FarmGame.IsWaterTowerPrize(r.Id)).Id;
        if (!Game.ClaimWaterTowerRewards(CurrentTime)) return;
        SaveProgress();
        PlayFarmSound(37);
        CloseWaterTower();
        if (gift != 0 && Game.SelectConstruction(gift)) BeginEdit(true);
    }

    private void AskDiscardTowerRewards()
    {
        PlayFarmSound(38);
        towerDialog = ResidentMessageBox.Confirm(TowerText("DISCARD_FIRST_CHARGE_GIFTS"));
    }

    private void AnswerTowerDialog(bool? answer)
    {
        if (!answer.HasValue) return;
        towerDialog = null;
        if (towerPage == TowerPage.Expiry)
        {
            if (Game.AcknowledgeExpiredWaterTower(CurrentTime)) SaveProgress();
            CloseWaterTower();
        }
        else if (WaterTowerRewardOpen && answer.Value && Game.DiscardWaterTowerRewards(CurrentTime))
        {
            SaveProgress();
            CloseWaterTower();
        }
    }

    private void BuildTowerControls()
    {
        if (WaterTowerRewardOpen)
        {
            AddDialogButton(dialogButtons, TowerImageBounds("buttonclose1", 700, 273), "放弃奖励", AskDiscardTowerRewards, focusable: false);
            AddDialogButton(dialogButtons, TowerImageBounds("buttonconfirm1", 512, 486), "领取奖励", ConfirmTowerPrizes, focusable: false);
        }
        else if (towerPage == TowerPage.Status)
        {
            void Close() { PlayFarmSound(38); CloseWaterTower(); }
            AddSidePaneDismiss(Close, Close);
            AddDialogButton(dialogButtons, AtManorSidePane(TowerImageBounds("bulletin_get_reward", 847, 699)), "收获", () =>
            {
                if (!Game.GetWaterTower(CurrentTime).Ready) return;
                PlayFarmSound(37);
                StartTowerHarvest();
            }, focusable: false);
        }
    }

    private void KeyWaterTower(KeyCode key)
    {
        if (towerDialog != null) { AnswerTowerDialog(towerDialog.Key(key)); return; }
        if (WaterTowerAnimating) return;
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (WaterTowerRewardOpen) AskDiscardTowerRewards();
            else { PlayFarmSound(38); CloseWaterTower(); }
        }
        else if (key is KeyCode.Return or KeyCode.Space)
        {
            if (WaterTowerRewardOpen) ConfirmTowerPrizes();
            else if (Game.GetWaterTower(CurrentTime).Ready) { PlayFarmSound(37); StartTowerHarvest(); }
        }
    }

    private Rect TowerImageBounds(string name, int x, int y)
    {
        var image = content.Picture("WaterTower_" + name);
        return new(x - image.Width / 2, y - image.Height / 2, image.Width, image.Height);
    }

    private void DrawTowerImage(DrawingContext g, string name, int x, int y)
    {
        var bounds = TowerImageBounds(name, x, y);
        g.DrawImage(content.Picture("WaterTower_" + name), bounds.X, bounds.Y);
    }

    private void DrawWaterTowerPage(DrawingContext g)
    {
        DrawScene(g);
        g.SetColorizeImages(false);
        var status = Game.GetWaterTower(CurrentTime);
        if (towerPage == TowerPage.Status) DrawWaterTowerStatus(g,status);
        else
        {
            DrawManorHud(g);
            if (WaterTowerRewardOpen) DrawTowerPrizes(g,status.Rewards);
        }
        towerDialog?.Draw(g, hud, content);
    }

    private void DrawWaterTowerStatus(DrawingContext g, WaterTowerStatus status)
    {
        BeginManorSidePane(g, 697);
        g.DrawImage(content.Picture("WaterTower_cropstoreback"), FieldLeft, 0);
        DrawTowerImage(g,"cropinfoback",854,222);
        DrawTowerImage(g,"buildinginfoback",854,443);
        FieldLabel(g,TowerText("name"),854,83,TowerCream);
        // adjustPosInStore applies a further ten-pixel offset specifically to item 14956.
        TowerActor().Draw(g,TowerStage(status),animationTime,853.5f,241 + 98);
        string description = TowerText("description").Replace("注：需充值解锁！","点好友水滴互浇。");
        hud.Wrap(g,description,new(723,388,263,111),IpadUi.UiFontSize,TowerCream);
        if (!status.Expired)
        {
            if (!status.Ready)
            {
                FieldLabel(g,content.Format($"水量({status.Water}/{FarmGame.WaterTowerCapacity})"),854,520,TowerInk);
                DrawTowerImage(g,"progressbarback",854,540);
                var bar = content.Picture("WaterTower_progressbar");
                int filled = bar.Width * status.Water / FarmGame.WaterTowerCapacity;
                if (filled > 0) g.DrawImage(bar, new Rect(854-bar.Width/2,540-bar.Height/2,filled,bar.Height),new Rect(0,0,filled,bar.Height));
                if (status.CountingDown) DrawTowerClock(g,"产出倒计时：",status.HarvestSeconds,574);
            }
            else DrawTowerImage(g,"bulletin_get_reward",847,699);
            DrawTowerClock(g,"剩余",status.RemainingSeconds,604);
        }
        g.DrawImage(content.Picture("WaterTower_buttonclose1"),FieldClose.X,FieldClose.Y);
        g.PopState();
    }

    private void DrawTowerClock(DrawingContext g,string prefix,int seconds,int y)
    {
        var back = content.Picture("WaterTower_croptimeback");
        int width = (int)MathF.Round(back.Width * 1.2f);
        g.DrawImage(back,854-width/2,y-back.Height/2,width,back.Height);
        string time = content.Format($"{prefix}{seconds/3600}小时{seconds%3600/60}分{seconds%60}秒");
        DrawTowerLabel(g,time,854,y,20,TowerCream);
    }

    private void DrawTowerLabel(DrawingContext g,string text,int x,int y,int size,Color color) =>
        hud.Text(g,text,x-hud.TextWidth(text,size)*.5f,y-hud.LineHeight(size)*.5f,size,color);

    private void DrawTowerPrizes(DrawingContext g,IReadOnlyList<CouponCost> prizes)
    {
        ManorHud.ShadeViewport(g, new(20, 20, 20, 200));
        DrawTowerImage(g,"playgameback",512,384);
        DrawTowerImage(g,"watertower_title",512,247);
        DrawTowerImage(g,"watertower_subtitle",512,303);
        for (int i = 0; i < prizes.Count; i++)
        {
            int x = prizes.Count switch { 3 => 512 + (i-1)*125, 2 => 432+i*160, _ => 512 };
            DrawTowerImage(g,"watertower_rewardback",x,384);
            var prize = prizes[i];
            DrawTowerImage(g,prize.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),x,prize.Id == 704 ? 378 : 384);
            if (prize.Id == 704) DrawTowerLabel(g,$"X {prize.Count}",x,400,IpadUi.UiFontSize-3,TowerInk);
        }
        DrawTowerImage(g,"buttonclose1",700,273);
        DrawTowerImage(g,"buttonconfirm1",512,486);
    }
}
