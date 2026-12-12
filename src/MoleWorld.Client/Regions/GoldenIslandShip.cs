using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Client.Animation;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private enum DockWindow { None, Details, Rewards }
    private enum ShipPrompt { Notice, Repair, Sail, Maintenance, Shop, Exchange, Coins }
    private DockWindow dockWindow;
    private ShipPrompt shipPrompt;
    private ResidentMessageBox? shipDialog;
    private long quotedShipTime, shipClockSecond;
    private double shipSecondStart;
    private int shipMap, shipCrew;
    private int[] cargoCards = [];
    private readonly Dictionary<string, Rect> shipFrames = [];
    private readonly Dictionary<string, string> shipStrings = [];
    internal bool InShipWindow => dockWindow != DockWindow.None || shipDialog != null;
    internal bool InShipRewards => dockWindow == DockWindow.Rewards;

    private double ShipClock()
    {
        long now = Now();
        if (shipClockSecond != now) { shipClockSecond = now; shipSecondStart = animation; }
        return now + Math.Clamp(animation - shipSecondStart, 0, .999);
    }

    private ASpriteSheet ShipAnimation()
    {
        if (shipSheet != null) return shipSheet;
        using var input = new MemoryStream(content.Data("GoldenIslandShipMotion"), false);
        return shipSheet = ASpriteSheet.Load(input, content.Picture("GoldenIslandShipSheet"));
    }

    private void LoadShipFrames()
    {
        if (shipFrames.Count > 0) return;
        using var doc = JsonDocument.Parse(content.Data("IslandShipArt"));
        foreach (var prop in doc.RootElement.GetProperty("frames").EnumerateObject())
        {
            var v = prop.Value;
            shipFrames.Add(prop.Name, new(v[0].GetInt32(), v[1].GetInt32(), v[2].GetInt32(), v[3].GetInt32()));
        }
        foreach (var prop in doc.RootElement.GetProperty("strings").EnumerateObject())
            shipStrings.Add(prop.Name, prop.Value.GetString()!);
    }

    private static Rect Around(int x, int y, int w, int h) => new(x - w / 2, y - h / 2, w, h);
    private void ShipSprite(DrawingContext g, string key, int x, int y, float scale = 1, int opacity = 255)
    {
        var crop = shipFrames[key];
        var dest = Around(x, y, (int)Math.Round(crop.Width * scale), (int)Math.Round(crop.Height * scale));
        if (opacity < 255)
        {
            g.SetColorizeImages(true);
            g.SetColor(new Color(255, 255, 255, opacity));
        }
        g.DrawImage(content.Picture("IslandShipAtlas"), dest, crop);
        if (opacity < 255) g.SetColorizeImages(false);
    }

    private bool HasShipFlag => game.State.Expansion == 4 && game.State.ShipReady && game.State.SailReady == 0 &&
        (game.HasReturnedCargo || Now() >= game.State.NextSail);
    private void LocateShip()
    {
        var b = game.Ship;
        follow = ledgerOpen = false;
        CenterOn(new(b.X + b.W * .5f, b.Y + b.H * .5f));
    }

    internal Vector2 ShipBodyPoint()
    {
        var b = game.Ship;
        return new Vector2(b.X + b.W * .5f, b.Y + b.H * .62f) - camera;
    }

    internal Rect ShipFlagBounds()
    {
        // AlarmFlag uses the ship origin and module 0 (370 x 295), with a bottom-centred anchor.
        int x = (int)Math.Round(510 + 37 - camera.X);
        int bottom = (int)Math.Round(1155 - .8 * 295 - camera.Y);
        return new(x - 39, bottom - 82, 79, 82);
    }

    private void DrawShipFlag(DrawingContext g, Rect view)
    {
        if (!HasShipFlag) return;
        var r = ShipFlagBounds();
        if (!r.Intersects(view)) return;
        LoadShipFrames();
        g.SetColorizeImages(false);
        ShipSprite(g, "finishalarm", r.X + 39, r.Y + 41);
        string icon = game.HasReturnedCargo ? "discover_treasure" : "discover_sail_tag";
        ShipSprite(g, icon, r.X + 39, r.Y + 29, 41f / shipFrames[icon].Height);
    }

    private bool TapDock(Vector2 point, Vector2 world)
    {
        if (game.State.Expansion < 4) return false;
        bool flag = HasShipFlag && ManorHud.Inside(ShipFlagBounds(), point);
        var b = game.Ship;
        if (!flag && !ManorHud.Inside(new(b.X, b.Y, b.W, b.H), world)) return false;
        follow = false;
        if (game.State.SailReady > Now()) return true;
        game.Cancel();
        game.AdvanceTimers(Now());
        LoadShipFrames();
        if (!flag) playUi(32);
        if (game.HasReturnedCargo)
        {
            playUi(37);
            cargoCards = game.State.Cargo.OrderBy(id => id is >= 701 and <= 704 ? 1 : 0).ToArray();
            dockWindow = DockWindow.Rewards;
            playUi(32);
        }
        else if (game.State.ShipReady && game.State.NextSail > Now())
        {
            quotedShipTime = game.State.NextSail;
            AskShip(ShipPrompt.Maintenance, "USE_VIPGOLD_RELEASE_SHIP", 10);
        }
        else
        {
            playUi(37);
            OpenShipDetails();
        }
        return true;
    }

    private void OpenShipDetails()
    {
        dockWindow = DockWindow.Details;
        shipMap = shipCrew = 0;
    }

    private void CloseShip()
    {
        dockWindow = DockWindow.None;
        shipDialog = null;
        cargoCards = [];
        playUi(38);
    }

    private void AskShip(ShipPrompt prompt, string key, int amount = 0)
    {
        shipPrompt = prompt;
        string text = shipStrings[key].Replace("%d", amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        shipDialog = prompt == ShipPrompt.Notice ? ResidentMessageBox.Notice(text) : ResidentMessageBox.Confirm(text);
    }

    private void OfferShipExchange()
    {
        int price = game.Map.Rules.HouseGold;
        shipPrompt = ShipPrompt.Exchange;
        shipDialog = game.State.Coins < price ? ResidentMessageBox.Notice(content.Format($"兑换一枚超级贝壳需要 {price} 摩尔豆。")) :
            ResidentMessageBox.Confirm(content.Format($"用 {price} 摩尔豆兑换一枚超级贝壳？"));
        if (game.State.Coins < price) shipPrompt = ShipPrompt.Notice;
    }

    private void AnswerShip(bool? accepted)
    {
        if (accepted == null) return;
        shipDialog = null;
        if (accepted == false) return;
        long now = Now();
        switch (shipPrompt)
        {
            case ShipPrompt.Repair:
                if (game.SpeedRepair(now, quotedShipTime)) CloseShip();
                break;
            case ShipPrompt.Sail:
                if (game.Sail(shipMap, shipCrew, now)) CloseShip();
                break;
            case ShipPrompt.Maintenance:
                if (game.State.Potatoes < 10 && game.State.NextSail > now) AskShip(ShipPrompt.Shop, "NO_VIPGOLD_CONTENT");
                else if (game.SpeedMaintenance(now, quotedShipTime) || (game.State.NextSail <= now && !game.HasReturnedCargo))
                    OpenShipDetails();
                break;
            case ShipPrompt.Shop: OfferShipExchange(); break;
            case ShipPrompt.Coins: CloseShip(); OpenIslandStore(4); break;
            case ShipPrompt.Exchange: game.ExchangeShell(); break;
        }
    }

    private void SelectShipMap(int index)
    {
        if (index < 0 || index >= game.Voyages.Maps.Length) { AskShip(ShipPrompt.Notice, "LOCK_SEARCH_MAP"); return; }
        var map = game.Voyages.Maps[index];
        if (!game.ChartReady(map)) { AskShip(ShipPrompt.Notice, "NOT_HAVE_SEARCH_MAP"); return; }
        shipMap = map.Id;
    }

    private void ChangeShipCrew(int delta)
    {
        if (shipMap == 0) return;
        if (shipCrew + delta > 4) return;
        if (delta > 0 && shipCrew >= game.AvailableStaff) AskShip(ShipPrompt.Notice, "MOLE_SHORTAGE_HINT");
        else shipCrew = Math.Clamp(shipCrew + delta, 0, 4);
    }

    private void SailFromDock()
    {
        playUi(37);
        if (shipMap == 0 || shipCrew == 0) { AskShip(ShipPrompt.Notice, "DISCOVER_SEACH_WARNING"); return; }
        var fare = game.Pool(shipMap, shipCrew);
        if (game.State.Coins < fare.Coins) { AskShip(ShipPrompt.Coins, "NO_GOLD_CONTENT"); return; }
        if (game.State.Potatoes < fare.Shells) { AskShip(ShipPrompt.Shop, "NO_VIPGOLD_CONTENT"); return; }
        if (fare.Shells > 0) AskShip(ShipPrompt.Sail, "USE_VIPGOLD_SAIL_CONTENT");
        else if (game.Sail(shipMap, shipCrew, Now())) CloseShip();
    }

    private void RepairFromDock()
    {
        long now = Now();
        if (game.State.RepairReady == 0) { game.Repair(now); return; }
        int cost = game.RepairSpeedCost(now);
        if (cost == 0) { game.AdvanceTimers(now); return; }
        quotedShipTime = game.State.RepairReady;
        AskShip(game.State.Potatoes < cost ? ShipPrompt.Shop : ShipPrompt.Repair,
            game.State.Potatoes < cost ? "NO_VIPGOLD_CONTENT" : "USE_VIPGOLD_UPGRADE_CONTENT", cost);
    }

    private static Rect ShipCardBounds(int slot) => Around(333 + slot % 4 * 129, 357 + slot / 4 * 130, 110, 60);
    private void ClaimCard(int id)
    {
        if (!game.ClaimShipGift(id, Now())) return;
        if (game.PendingShipGift != 0)
        {
            dockWindow = DockWindow.None;
            playUi(37);
            if (game.PendingDecor is {Kind:36} d && game.NearestWaterSite(d) is {} site)
                CenterOn(site.Center);
            else Center();
        }
        else if (!game.HasReturnedCargo) CloseShip();
    }

    private void AddShipControls(Action<Rect, string, Action> add)
    {
        if (AddPromptControls(shipDialog, AnswerShip, add)) return;
        if (InShipRewards)
        {
            add(Around(778, 236, 69, 69), "关闭船货", CloseShip);
            for (int i = 0; i < cargoCards.Length; i++)
            {
                int cargo = cargoCards[i];
                add(cargo is >= 701 and <= 704 ? ShipCurrencyBounds(i) : ShipCardBounds(i), "领取船货", () => ClaimCard(cargo));
            }
            return;
        }
        add = AddSidePanelControls(add, 592, "关闭码头", CloseShip);
        add(Around(964, 49, 69, 69), "关闭码头", CloseShip);
        if (!game.State.ShipReady)
        {
            bool working = game.State.RepairReady != 0;
            add(Around(685, 679, working ? 132 : 125, working ? 104 : 98), working ? "加速修船" : "修船", RepairFromDock);
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            int route = i;
            add(Around(808, 452 + 61 * i, 276, 51), "选择航线", () => SelectShipMap(route));
        }
        add(Around(640, 363, 50, 55), "减少船员", () => ChangeShipCrew(-1));
        add(Around(990, 363, 50, 55), "增加船员", () => ChangeShipCrew(1));
        add(Around(732, 713, 132, 104), "出航", SailFromDock);
        add(Around(867, 713, 132, 104), "兑换", OfferShipExchange);
    }

    internal bool ShipKey(KeyCode key)
    {
        if (!InShipWindow) return false;
        if (shipDialog != null) AnswerShip(shipDialog.Key(key));
        else if (key is KeyCode.Escape or KeyCode.Back) CloseShip();
        else if (InShipRewards) { if (key is KeyCode.Return or KeyCode.Space && game.State.Cargo.Count>0) ClaimCard(game.State.Cargo[0]); }
        else if (!game.State.ShipReady) { if (key is KeyCode.Return or KeyCode.Space) RepairFromDock(); }
        else if (key is KeyCode.Left or KeyCode.Right) ChangeShipCrew(key == KeyCode.Right ? 1 : -1);
        else if (key is KeyCode.Down or KeyCode.Up) SelectShipMap(Math.Clamp(shipMap == 0 ? 0 : shipMap-801+(key==KeyCode.Down ? 1 : -1),0,3));
        else if (key is KeyCode.Return or KeyCode.Space) SailFromDock();
        return true;
    }
}
