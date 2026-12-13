using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private Rect UpgradeButton => AnchorManorControl(new(823, 75, 183, 52), right: true, bottom: false);
    private Tile? movingStructure;
    private bool editingFromStore;

    private double placementErrorUntil;
    internal string? PlacementError => EditingObject && animationTime < placementErrorUntil ? editHint : null;

    private void ShowPlacementError(string message)
    {
        editHint = message;
        placementErrorUntil = animationTime + 4;
        PlayFarmSound(38);
    }

    private int remainingOrder;
    private bool batchPlacement;
    private Rect FinishOrder => AnchorManorControl(new(783, 18, 218, 52), right: true, bottom: false);

    private void BeginEdit(bool place, int quantity = 1)
    {
        placementErrorUntil = 0;
        remainingOrder = quantity;
        batchPlacement = quantity > 1;
        editingFromStore = false;
        movingStructure = null;
        editDialog = EditDialog.None;
        focusedEditTool = null;
        roadHighlight = false;
        stockOpen = false;
        stockPlacement = null;
        placementFlipped = false;
        editing = true;
        placing = place;
        selected = place ? ViewCenterTile() : null;
        newDraftAwaitingTap = place;
        editHint = place ? "点击空地放置" + ManorCatalog.Default.FindItem(Game.SelectedConstructionId)?.Name :
            "点选已建好的建筑查看升级，或前往商店建造";
        if (selected is {} center && PlacementItem() is { Type: 5 } house && !PlacementValid(center, house))
        {
            // Start a new house on nearby free ground if the camera centre is occupied.
            // Never adjust a location the player has already chosen.
            selected = NearbyHouseSite(center, house);
        }
        if (place && Game.SelectedConstructionId == FarmGame.FirstBridgeId && scene.FirstBridge is {} bridge)
        {
            selected = bridge.Front;
            newDraftAwaitingTap = false;
            camera = ClampCamera(scene.BedFoot(bridge.Front) - new System.Numerics.Vector2(Width * .5f, Height * .5f));
            editHint = "河上已标出桥址，点绿勾建造";
        }
        else if (place && FarmGame.IsCrossing(Game.SelectedConstructionId))
        {
            FocusPlacementAtViewCenter();
            editHint = Game.SelectedConstructionId == FarmGame.HighlandStepsId ? "将台阶拖到高地的青色标记，再点绿勾" : "将桥拖到两岸之间，再点绿勾";
        }
        if (place && Game.SelectedConstructionId == FarmGame.MermaidId && Game.Map.MermaidSite is {} sea)
        {
            selected = sea;
            newDraftAwaitingTap = false;
            placementFlipped = true;
            camera = ClampCamera(scene.Center(sea) - new System.Numerics.Vector2(Width * .5f, Height * .5f));
            editHint = "点击标出的海岸位置摆放美人鱼摩尔";
        }
    }

    private Tile NearbyHouseSite(Tile center, CatalogItem house)
    {
        Tile best = center;
        float distance = float.MaxValue;
        var origin = ToScreen(center);
        for (int x = 0; x < Game.Map.Width; x++)
            for (int y = 0; y < Game.Map.Height; y++)
            {
                var candidate = new Tile(x, y);
                var point = ToScreen(candidate);
                float d = System.Numerics.Vector2.DistanceSquared(origin, point);
                if (d >= distance || !IsMapFocusVisible(point) || !Game.CanPreviewPlacement(null, candidate, house.Id, false, false)) continue;
                best = candidate;
                distance = d;
            }
        return best;
    }

    private void ToggleEdit()
    {
        if (!editing) { Game.EnterEditMode(); BeginEdit(false); return; }
        if (Game.PendingYaliGift != null && Game.FinishYaliGift(CurrentTime)) SaveProgress();
        if (StoringEditObjects) { bulkStoreSites.Clear(); SaveProgress(); }
        batchPlacement = false;
        editing = placing = false;
        divinePlacementQueue.Clear();
        editDialog = EditDialog.None;
        movingStructure = null;
        stockOpen = false;
        stockPlacement = null;
        placementFlipped = false;
        editHint = null;
        if (candyToDrop == 0) Game.SelectConstruction(FarmGame.LandId);
        candyToDrop = 0;
        if (editingFromStore)
        {
            editingFromStore = false;
            page = Page.Shop;
        }
    }

    private void PlaceAt(Tile target)
    {
        placementErrorUntil = 0;
        if (Game.PendingYaliGift != null)
        {
            if (!Game.PlaceYaliGift(target, CurrentTime, placementFlipped)) return;
            PlayFarmSound(40);
            ToggleEdit();
            selected = null;
            SaveProgress();
            return;
        }
        if (candyToDrop != 0) { PlaceCandy(target); return; }
        if (stockPlacement is {} stock)
        {
            if (!Game.PlaceStored(stock.Id, stock.Grade, target, placementFlipped, CurrentTime)) { ShowPlacementError("此处无法摆放，请换一块空地"); return; }
            PlayFarmSound(40);
            StartPlacedBuildingAnimation(target, stock.Id);
            selected = target;
            if (BeginNextDivinePlacement()) return;
            ToggleEdit();
            return;
        }
        if (movingStructure is {} animal)
        {
            if (animal != target || placementFlipped != Game.IsFlipped(animal))
            {
                if (!Game.EditStructure(animal, target, placementFlipped, CurrentTime))
                {
                    ShowPlacementError("此处无法摆放，请换一块空地");
                    return;
                }
                if (buildingAnimationStarts.Remove(animal, out var started)) buildingAnimationStarts[target] = started;
                SaveProgress();
            }
            PlayFarmSound(40);
            ClearDraft();
            return;
        }
        if (!Game.PlaceConstruction(target, CurrentTime, placementFlipped))
        {
            ShowPlacementError(FarmGame.IsCrossing(Game.SelectedConstructionId) ? "请将桥或台阶放在标记处" :
                Game.PendingSeabedItem == Game.SelectedConstructionId ? "此处无法摆放，请换一块空地" : Game.Status);
            return;
        }
        PlayFarmSound(40);
        if (batchPlacement && --remainingOrder > 0 && PlacementItem() is {} next && Game.ShopOrderCapacity(next) > 0)
        {
            // Only a confirmed placement spends currency. Suggest a free neighbouring footprint.
            newDraftAwaitingTap = true;
            foreach (int dx in new[] { 1, -1 })
            {
                Tile candidate = target;
                int width = (dx == 1) != placementFlipped ? next.SizeY : next.SizeX;
                for (int step = 0; step < Math.Max(1, width); step++)
                    candidate = FarmMap.Neighbor(candidate, dx, -1);
                if (!Game.Map.Contains(candidate) || !IsMapFocusVisible(ToScreen(candidate)) || !PlacementValid(candidate, next)) continue;
                selected = candidate;
                break;
            }
            SaveProgress();
            return;
        }
        ToggleEdit();
        selected = null;
        SaveProgress();
    }

    private void SelectForEdit(Tile tile)
    {
        selected = Game.ResolveSite(tile);
        if (BeginMoveObject(selected.Value)) return;
        var item = ManorCatalog.Default.FindItem(Game.GetStructureId(selected.Value));
        if (item == null) { editHint = "请点选庄园里的建筑"; return; }
        int grade = Game.GetUpgradeLevel(selected.Value);
        editHint = item.Field("update_cost1") <= 0 ? item.Name : item.Name +
            (grade == 0 ? "  ·  尚未升级" : content.Format($"  ·  已升级 {grade} 次"));
    }

    private int UpgradePrice()
    {
        return (movingStructure ?? selected) is {} tile ? Game.GetBuildingUpgradeOffer(tile).Price : 0;
    }

    private void UpgradeSelected()
    {
        if ((movingStructure ?? selected) is {} tile) OpenBuildingUpgrade(tile);
    }

    private void DrawEditControls(DrawingContext g)
    {
        if (stockOpen) { DrawWarehouse(g); return; }
        if (!editing) return;
        if (batchPlacement) hud.Button(g, FinishOrder, content.Format($"剩余 {remainingOrder} 件   结束购买"), literal: true);
        if (PlacementError is {} error)
        {
            int width = Math.Min(510, hud.TextWidth(error, 20) + 36);
            Rect panel = new((Width - width) / 2, 20, width, 52);
            ManorHud.Panel(g, panel, ManorHud.Brown, ManorHud.Cream);
            hud.Wrap(g, error, new(panel.X + 14, panel.Y + 11, width - 28, 32), 20, ManorHud.Ink);
        }
        DrawEditTools(g);
    }
}
