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

    private enum PlacementSource { Single, Shop, Inventory, Warehouse, Studio }
    private PlacementSource placementSource;

    private void BeginEdit(bool place, PlacementSource source = PlacementSource.Single)
    {
        placementErrorUntil = 0;
        placementSource = source;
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
        selected = null;
        if (place) FocusPlacementAtViewCenter();
        editHint = place ? "点击空地放置" + ManorCatalog.Default.FindItem(Game.SelectedConstructionId)?.Name :
            "点选已建好的建筑查看升级，或前往商店建造";
        if (place && Game.SelectedConstructionId == FarmGame.FirstBridgeId && scene.FirstBridge is {} bridge)
        {
            selected = bridge.Front;
            camera = ClampCamera(scene.BedFoot(bridge.Front) - new System.Numerics.Vector2(Width * .5f, Height * .5f));
            editHint = "河上已标出桥址，点绿勾建造";
        }
        else if (place && FarmGame.IsCrossing(Game.SelectedConstructionId))
        {
            editHint = Game.SelectedConstructionId == FarmGame.HighlandStepsId ? "将台阶拖到高地的青色标记，再点绿勾" : "将桥拖到两岸之间，再点绿勾";
        }
        if (place && Game.SelectedConstructionId == FarmGame.MermaidId && Game.Map.MermaidSite is {} sea)
        {
            selected = sea;
            placementFlipped = true;
            camera = ClampCamera(scene.Center(sea) - new System.Numerics.Vector2(Width * .5f, Height * .5f));
            editHint = "点击标出的海岸位置摆放美人鱼摩尔";
        }
    }

    private void ToggleEdit()
    {
        if (!editing) { Game.EnterEditMode(); BeginEdit(false); return; }
        if (Game.PendingYaliGift != null && Game.FinishYaliGift(CurrentTime)) SaveProgress();
        if (StoringEditObjects) { bulkStoreSites.Clear(); SaveProgress(); }
        placementSource = PlacementSource.Single;
        editing = false;
        stockOpen = false;
        ClearDraft();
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
            var item = ManorCatalog.Default.FindItem(stock.Id)!;
            if (placementSource is PlacementSource.Inventory or PlacementSource.Warehouse &&
                item.Type != 5 && !Game.NeedsWorkerToRetrieve(item) &&
                Game.StoredStructures.FirstOrDefault(s => s.Id == stock.Id && s.Grade == stock.Grade) is { Id: > 0 } next)
            {
                stockPlacement = next;
                PrepareNextPlacement(target, item, next.Flipped);
            }
            else ToggleEdit();
            SaveProgress();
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
        int id = Game.SelectedConstructionId;
        bool divine = Game.PlacingDivinePrize;
        if (!Game.PlaceConstruction(target, CurrentTime, placementFlipped, fromStore: placementSource == PlacementSource.Shop))
        {
            ShowPlacementError(FarmGame.IsCrossing(Game.SelectedConstructionId) ? "请将桥或台阶放在标记处" :
                Game.PendingSeabedItem == Game.SelectedConstructionId || Game.AlicePendingItem == Game.SelectedConstructionId ||
                    Game.PlacingCaribbeanPrize || Game.SpringPendingItem != 0 || Game.WaterTowerDraftId != 0 ||
                    Game.GreenRicePendingItem != 0 || Game.LahmPendingItem != 0 || divine
                    ? "此处无法摆放，请换一块空地" : Game.Status);
            return;
        }
        PlayFarmSound(40);
        if (divine)
        {
            StartPlacedBuildingAnimation(target, id);
            AdvanceDivinePayout();
            SaveProgress();
            return;
        }
        bool another = placementSource switch
        {
            PlacementSource.Shop => Game.CanBuyAnother(id),
            PlacementSource.Inventory or PlacementSource.Studio => Game.GiftInventory.ContainsKey(id),
            _ => false
        };
        if (another) PrepareNextPlacement(target, ManorCatalog.Default.FindItem(id)!);
        else ToggleEdit();
        SaveProgress();
    }

    private void PrepareNextPlacement(Tile last, CatalogItem item, bool flipped = false)
    {
        focusedEditTool = null;
        placementFlipped = flipped;
        if (item.BuildSeconds > 1) { FocusPlacementAtViewCenter(); return; }

        selected = last;
        foreach (var candidate in PlacementGrid.Neighbors(last, item.SizeX, item.SizeY))
        {
            if (!ManorHud.Inside(ManorWorldBounds(), scene.Center(candidate)) || !PlacementValid(candidate, item)) continue;
            selected = candidate;
            break;
        }
        // Porter.moveToBaseTile: centers the front vertex after choosing a tile, even across the viewport edge.
        camera = ClampCamera(scene.ActorFoot(selected.Value) - ZoomCenter);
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
