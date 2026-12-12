using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private Tile? buildingInfoSite;
    private int buildingButtonFocus;
    private bool buildingKeyboardFocus;
    private string BuildingLabel(string key) => content.Strings("BuildingPopulation")[key];
    internal Tile? InformationBuildingSite => buildingInfoSite;
    internal bool InBuildingInfo => page == Page.BuildingInfo;

    private enum HouseAction { Upgrade, Remodel, MusicReset, MusicChange, Warehouse, Reclaim, GatherAll, PlantAll, PetHome }
    private readonly record struct HouseButton(HouseAction Action, string Image, int X, int Y, int Width, int Height)
    {
        public Rect Bounds => new(X - Width / 2, Y - Height / 2, Width, Height);
    }

    private bool TryOpenBuildingInfo(Tile site)
    {
        site = Game.ResolveSite(site);
        if (ManorCatalog.Default.FindItem(Game.GetStructureId(site)) is not {} house ||
            (house.Type != 5 && !FarmGame.IsCropHouse(house.Id) && house.Id is not (6003 or 6006 or 6007 or 6011 or 14152 or 16059 or FarmGame.PetHomeId)))
            return false;
        buildingReclaimOpen = false;
        petHomeOpen = false;
        buildingInfoSite = site;
        buildingButtonFocus = 0;
        buildingKeyboardFocus = false;
        page = Page.BuildingInfo;
        return true;
    }

    private void ReturnToOpenBuildingInfo()
    {
        if (buildingInfoSite is {} site && TryOpenBuildingInfo(site)) return;
        page = Page.Manor;
    }

    // BuildingView uses the same object frame, room name and note across its three detail modes.
    private void DrawBuildingPane(DrawingContext g, Tile site, CatalogItem house)
    {
        g.DrawImage(content.Picture("FieldEdge"), FieldLeft, 0);
        g.DrawImage(content.Picture("FieldInfo"), 721, 57);
        var roomInk = new Color(255, 255, 204);
        FieldLabel(g, house.Name, 854, 72, roomInk);
        // showGameRoomInfo uses the base property image even after the map building has been upgraded.
        var portrait = house.Type == 6 ? content.Catalog.World(house.Id) : content.Catalog.Structure(house.Id, Game.GetUpgradeLevel(site));
        if ((portrait ?? content.Catalog.Icon(house.Id)) is {} image)
        {
            int maxSize = content.Picture("FieldInfo").Width;
            float scale = Math.Min(1f, (float)maxSize / Math.Max(image.Source.Width, image.Source.Height));
            int w = (int)MathF.Round(image.Source.Width * scale), h = (int)MathF.Round(image.Source.Height * scale);
            image.Draw(g, content, new(854 - w / 2, 234 - h / 2, w, h));
        }
        g.DrawImage(content.Picture("FieldClose"), FieldClose.X, FieldClose.Y);
        g.DrawImage(content.Picture("FieldNote"), 722, 381);
        DrawArcadeRoomDescription(g, house.Description, roomInk);
    }

    private int BuildingButtons(Tile site, CatalogItem item, Span<HouseButton> buttons)
    {
        int count = 0;
        if (FarmGame.IsCropHouse(item.Id))
        {
            buttons[count++] = new(HouseAction.GatherAll, "FieldGatherAll", 854, 657, 164, 52);
            buttons[count++] = new(HouseAction.PlantAll, "FieldPlantAll", 854, 579, 164, 52);
            return count;
        }
        if (Game.GetBuildingUpgradeOffer(site).Price > 0)
            buttons[count++] = new(HouseAction.Upgrade, "BuildingUpgrade", 854, item.Type == 5 ? 657 : 680, 183, 52);
        if (item.Type == 5) buttons[count++] = new(HouseAction.Remodel, "BuildingRemodel", 854, 717, 183, 52);
        if (item.Id == 6011)
        {
            buttons[count++] = new(HouseAction.MusicReset, "BuildingMusicReset", 854, 625, 193, 62);
            buttons[count++] = new(HouseAction.MusicChange, "BuildingMusicChange", 854, 695, 193, 62);
        }
        if (item.Id == 14152)
        {
            buttons[count++] = new(HouseAction.Warehouse, "BuildingWarehouse", 854, 579, 163, 52);
            buttons[count++] = new(HouseAction.Reclaim, "BuildingReclaim", 854, 657, 163, 52);
        }
        if (item.Id == 16059) buttons[count++] = new(HouseAction.Warehouse, "BuildingWarehouse", 854, 657, 163, 52);
        if (item.Id == FarmGame.PetHomeId) buttons[count++] = new(HouseAction.PetHome, "BuildingWarehouse", 854, 657, 163, 52);
        return count;
    }

    private readonly HouseButton[] buildingButtons = new HouseButton[4];

    private void BuildHouseControls()
    {
        void Close() { page = Page.Manor; PlayFarmSound(38); }
        AddSidePaneDismiss(Close, Close);
        if (buildingInfoSite is not {} site || ManorCatalog.Default.FindItem(Game.GetStructureId(site)) is not {} item) return;
        int count = BuildingButtons(site, item, buildingButtons);
        for (int index = 0; index < count; index++)
        {
            HouseButton button = buildingButtons[index];
            string name = button.Action switch
            {
                HouseAction.Upgrade => "升级", HouseAction.Remodel => "改建", HouseAction.MusicReset => "恢复音乐",
                HouseAction.MusicChange => "选择音乐", HouseAction.Warehouse => "仓库", HouseAction.Reclaim => "回收",
                HouseAction.GatherAll => "全部收获", HouseAction.PlantAll => "全部种植", HouseAction.PetHome => "拉姆家园",
                _ => item.Name
            };
            AddDialogButton(dialogButtons, AtManorSidePane(button.Bounds), name, () => ActivateBuildingButton(button.Action, site, item.Id), focusable: false);
        }
    }

    private void DrawBuildingInfo(DrawingContext g)
    {
        DrawScene(g, showFarmAmounts: true);
        if (petHomeOpen) { DrawPetHome(g); return; }
        if (buildingReclaimOpen) { DrawBuildingReclaim(g); return; }
        if (buildingInfoSite is not {} site || ManorCatalog.Default.FindItem(Game.GetStructureId(site)) is not {} item) return;
        BeginManorSidePane(g, 697);
        DrawBuildingPane(g, site, item);
        if (item.Id == FarmGame.PetHomeId) DrawPetHomeCorner(g);
        if (item.Type == 5)
        {
            var ink = new Color(153, 51, 0);
            FieldLabel(g, BuildingLabel("ALLWORKER").Replace("%d", Game.ResidentCount.ToString()), 769, 600, ink, false);
            FieldLabel(g, BuildingLabel("DORKER_BY_ROOM").Replace("%d", Game.HousedResidentCount.ToString()), 769, 560, ink, false);
        }
        else if (item.Field("use_cool_down") > 0 && Game.GetProduction(site, CurrentTime) is { IntervalSeconds: > 0 } output)
            DrawArcadeRoomProduction(g, output);

        int count = BuildingButtons(site, item, buildingButtons);
        for (int index = 0; index < count; index++)
        {
            HouseButton button = buildingButtons[index];
            var bounds = button.Bounds;
            g.DrawImage(content.Picture(button.Image), bounds.X, bounds.Y);
            if (button.Action == HouseAction.Upgrade)
            {
                var offer = Game.GetBuildingUpgradeOffer(site);
                FieldLabel(g, offer.Price.ToString(), bounds.X + 112, button.Y, new Color(255, 0, 0));
                var currency = content.Picture(offer.UsesShells ? "HudShell" : "HudGold");
                g.DrawImage(currency, bounds.X + bounds.Width - 26 - currency.Width / 2, button.Y - currency.Height / 2);
            }
            if (buildingKeyboardFocus && index == buildingButtonFocus) DrawArcadeFocus(g, bounds);
        }
        g.PopState();
    }

    private void KeyBuildingInfo(KeyCode key)
    {
        if (petHomeOpen) { KeyPetHome(key); return; }
        if (buildingReclaimOpen) { KeyBuildingReclaim(key); return; }
        if (key is KeyCode.Escape or KeyCode.Back) { page = Page.Manor; PlayFarmSound(38); return; }
        if (buildingInfoSite is not {} site || ManorCatalog.Default.FindItem(Game.GetStructureId(site)) is not {} item) return;
        int count = BuildingButtons(site, item, buildingButtons);
        if (count == 0) return;
        if (key is KeyCode.Up or KeyCode.Left or KeyCode.Down or KeyCode.Right)
        {
            buildingButtonFocus = (buildingButtonFocus + (key is KeyCode.Up or KeyCode.Left ? count - 1 : 1)) % count;
            buildingKeyboardFocus = true;
        }
        else if (key is KeyCode.Return or KeyCode.Space)
            ActivateBuildingButton(buildingButtons[Math.Min(buildingButtonFocus, count - 1)].Action, site, item.Id);
    }

    private void ActivateBuildingButton(HouseAction action, Tile site, int id)
    {
        switch (action)
        {
            case HouseAction.PetHome: OpenPetHome(); break;
            case HouseAction.Upgrade: OpenBuildingUpgrade(site); break;
            case HouseAction.Remodel: OpenHouseRemodel(site); break;
            case HouseAction.MusicReset: ResetManorMusic(); break;
            case HouseAction.MusicChange: OpenMusicHall(); break;
            case HouseAction.Warehouse: page = Page.Manor; OpenNativeStock(id); break;
            case HouseAction.Reclaim: OpenBuildingReclaim(scene.Center(site)); break;
            case HouseAction.GatherAll: GatherFromHouse(id); break;
            case HouseAction.PlantAll:
                PlayFarmSound(37);
                OpenFieldSeeds(FarmGame.CropHouseBed(id), id);
                break;
        }
    }
}
