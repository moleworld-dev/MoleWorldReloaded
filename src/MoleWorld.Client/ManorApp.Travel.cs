using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum TravelScreen { Shore, Saves, Departure }
    private static readonly Rect TravelBack = new(945,10,69,69);
    private static readonly Rect LocalEstates = new(725,19,185,47);
    private static readonly Rect CaribbeanButton = new(524,19,185,47);
    private static readonly Rect DepartureYes = new(386,438,122,52);
    private static readonly Rect DepartureNo = new(551,438,122,52);
    private static readonly Rect DepartureOk = new(459,438,122,52);
    private static readonly Estate[] Destinations = [Estate.Home,Estate.Summer,Estate.Winter];
    private static readonly string[] EstateNames = ["主庄园","夏日庄园","冬日庄园"];
    private static readonly string[] EstatePreviews = ["TravelHome","TravelSummer","TravelWinter"];
    private ResidentRosterView? residents;
    private readonly ResidentCrowd crowd = new();
    private TravelScreen travelScreen;
    private bool departedFromManor;
    private bool UsesWesternShoreBackdrop => page == Page.Travel && !departedFromManor;
    private int travelFocus;
    private bool travelKeyFocus;
    private string[]? flightMessages;

    private void OpenResidents()
    {
        residents ??= new ResidentRosterView(Journal, () => OpenStoreItem(19001), QuestAction, WorkRecall);
        residents.Open();
        page = Page.Residents;
    }

    private void OpenResidentShortage()
    {
        page = Page.Manor;
        presentedQuest = (Game.ActiveQuestId, false);
        manorNotice = ResidentMessageBox.ForStaffShortage();
    }

    private void OnMainQuestWorkforceChanged(int change)
    {
        // Quest.accept emits a MovableIcon at 45% of the height from the bottom.
        if (change < 0)
            farmAmounts.Add((camera + new Vector2(Width * .5f, Height * .55f), change, "HudMole", animationTime));
    }

    private void OnWorkRecallSettled(int shellsSpent)
    {
        if (shellsSpent > 0)
            farmAmounts.Add((camera + new Vector2(Width / 2, Height / 2 - 2 * scene.TileHeight),
                -shellsSpent, "FieldShell", animationTime));
        SaveProgress();
    }

    private void AnswerManorNotice(ResidentMessageBox notice, bool? answer)
    {
        if (answer is not bool accepted) return;
        manorNotice = null;
        if (notice.ManorShopItem is not {} item) return;
        PlayFarmSound(accepted ? 37 : 38);
        if (accepted && store.OpenQuestItem(Game, item)) page = Page.Shop;
    }

    private void OpenTravel()
    {
        travelFocus = 0;
        travelKeyFocus = false;
        travelScreen = TravelScreen.Shore;
        departedFromManor = false;
        page = Page.Travel;
    }

    private void OfferIslandDeparture()
    {
        departedFromManor = page == Page.Manor;
        travelScreen = TravelScreen.Departure;
        travelFocus = 0;
        page = Page.Travel;
    }

    private void BackTravel()
    {
        if (travelScreen == TravelScreen.Shore || departedFromManor) page = Page.Manor;
        else OpenTravel();
    }

    private static Rect SaveSlot(int n) => new(115,164+151*n,794,127);

    private void DrawTravel(DrawingContext g)
    {
        // A shortcut to the real western-shore viewport. Keep the manor player's camera intact.
        var before = camera;
        try
        {
            if (UsesWesternShoreBackdrop) camera = Vector2.Zero;
            DrawScene(g);
        }
        finally { camera = before; }
        g.SetColorizeImages(false);
        if (travelScreen == TravelScreen.Departure)
        {
            if (flightMessages == null)
            {
                using var json=JsonDocument.Parse(content.Data("TravelMessages"));
                flightMessages=json.RootElement.EnumerateArray().Select(v=>v.GetString()!).ToArray();
            }
            bool unlocked = Game.Level >= 18;
            ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
            g.DrawImage(content.Picture("TravelMessage"),309,240);
            hud.Wrap(g,flightMessages[unlocked ? 1 : 0],new(379,285,286,110),20,new Color(255,255,204));
            if (unlocked)
            {
                g.DrawImage(content.Picture("TravelCancel"),DepartureNo.X,DepartureNo.Y);
                g.DrawImage(content.Picture("TravelConfirm"),DepartureYes.X,DepartureYes.Y);
                if (travelKeyFocus)
                {
                    Rect focus=travelFocus==0 ? DepartureYes : DepartureNo;
                    g.SetColor(ManorHud.Cream); g.DrawRect(focus.X-2,focus.Y-2,focus.Width+4,focus.Height+4);
                }
            }
            else g.DrawImage(content.Picture("TravelConfirm"),DepartureOk.X,DepartureOk.Y);
            return;
        }
        if (travelScreen == TravelScreen.Saves)
        {
            ManorHud.ShadeViewport(g, new(31, 46, 40, 180));
            hud.Text(g,"本地庄园存档",116,89,34,Color.White);
            for (int i=0;i<Destinations.Length;i++)
            {
                Rect r = SaveSlot(i);
                ManorHud.Panel(g,r,i==travelFocus ? ManorHud.Orange : ManorHud.Brown,ManorHud.Cream);
                g.DrawImage(content.Picture(EstatePreviews[i]),r.X+22,r.Y+17);
                hud.Text(g,EstateNames[i],r.X+527,r.Y+28,26,ManorHud.Ink);
                if (Destinations[i]==estate) hud.Text(g,"当前庄园",r.X+527,r.Y+74,18,ManorHud.Brown);
            }
        }
        else
        {
            hud.Button(g,CaribbeanButton,"加勒比活动",travelFocus==1);
            hud.Button(g,LocalEstates,"本地庄园存档",travelFocus==2);
            // The seaplane itself sits in the same 180 x 150 hotspot as in VillageLayer.
            ManorHud.Panel(g,new(16,293,171,54),travelFocus==0 ? ManorHud.Orange : ManorHud.Brown,ManorHud.Cream);
            hud.Text(g,"黄金岛水上飞机",26,304,22,ManorHud.Ink);
        }
        g.DrawImage(content.Picture("TitleClose"),TravelBack.X,TravelBack.Y);
    }

    private void BuildTravelControls()
    {
        void Button(Rect area, string label, Action action) =>
            AddDialogButton(dialogButtons, area, label, action, focusable: false);
        if (travelScreen == TravelScreen.Departure)
        {
            if (Game.Level < 18) Button(DepartureOk, "确定", BackTravel);
            else
            {
                Button(DepartureYes, "出发", TryVisitIsland);
                Button(DepartureNo, "取消", BackTravel);
            }
            return;
        }
        Button(TravelBack, "返回", BackTravel);
        if (travelScreen == TravelScreen.Saves)
        {
            for (int i = 0; i < Destinations.Length; i++)
            {
                Estate destination = Destinations[i];
                Button(SaveSlot(i), EstateNames[i], () => SwitchEstate(destination));
            }
            return;
        }
        Button(IslandPlane, "黄金岛水上飞机", OfferIslandDeparture);
        Button(new(16, 293, 171, 54), "黄金岛水上飞机", OfferIslandDeparture);
        Button(CaribbeanButton, "加勒比活动", OpenCaribbean);
        Button(LocalEstates, "本地庄园存档", OpenEstateChoices);
    }

    private void OpenEstateChoices()
    {
        travelScreen = TravelScreen.Saves;
        travelFocus = Array.IndexOf(Destinations, estate);
    }

    private void TravelKey(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back || key==(KeyCode)'T') { BackTravel(); return; }
        int count=travelScreen==TravelScreen.Departure ? (Game.Level<18 ? 1 : 2) : 3;
        if (key is KeyCode.Right or KeyCode.Down or KeyCode.Tab) { travelKeyFocus=true; travelFocus=(travelFocus+1)%count; }
        else if (key is KeyCode.Left or KeyCode.Up) { travelKeyFocus=true; travelFocus=(travelFocus+count-1)%count; }
        else if (key is KeyCode.Return or KeyCode.Space)
        {
            if (travelScreen == TravelScreen.Departure)
            {
                if (Game.Level >= 18 && travelFocus == 0) TryVisitIsland();
                else BackTravel();
            }
            else if (travelScreen == TravelScreen.Saves) SwitchEstate(Destinations[travelFocus]);
            else if (travelFocus == 0) OfferIslandDeparture();
            else if (travelFocus == 1) OpenCaribbean();
            else OpenEstateChoices();
        }
    }
}
