using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private Rect MoveSign => AnchorManorControl(new(15, 664, 132, 104), right: false, bottom: true);
    private Rect ReturnSign => AnchorManorControl(new(877, 664, 132, 104), right: true, bottom: true);

    private Rect AnchorManorControl(Rect bounds, bool right, bool bottom)
    {
        Rect view = SafeUiViewport(MapViewport);
        bounds.X += right ? view.X + view.Width - Width : view.X;
        bounds.Y += bottom ? view.Y + view.Height - Height : view.Y;
        return bounds;
    }
    private enum EditDialog { None, Message, Store, Delete, StoreAll, LocateWarehouse, AbandonCaribbean, AbandonRoyalShell, AbandonDivine }
    private bool NeedsAbandonConfirmation => Game.PlacingCaribbeanPrize || Game.PlacingRoyalShellPrize || Game.PlacingDivinePrize;
    private EditDialog editDialog;
    private ResidentMessageBox? editPrompt;
    private int? focusedEditTool, pressedEditTool;
    private readonly Queue<Tile> bulkStoreSites = new();
    private int bulkStoreId;
    private double bulkStoreElapsed;
    internal bool StoringEditObjects => bulkStoreSites.Count > 0;
    private static readonly string[] EditTools = ["EditConfirm", "EditFlip", "FieldDelete", "EditStore", "IslandStoreAll"];
    private bool roadHighlight, placementFlipped;
    private Tile? dragSource;
    private Vector2 grabOffset;
    private (int X, int Y) placementReference;
    private (FarmGame? Game, long Revision, Tile? Source, Tile Destination, int Id, bool Flip, bool Stock) checkedPlacement;
    private bool validPlacement;
    internal bool EditingObject => editing && placing && selected.HasValue;
    internal Tile? PreviewTile => EditingObject ? selected : null;
    internal bool HighlightingRoads => editing && roadHighlight;
    private CatalogItem? PlacementItem() => ManorCatalog.Default.FindItem(candyToDrop != 0 ? candyToDrop : movingStructure is {} site
        ? Game.GetStructureId(site) : stockPlacement?.Id ?? Game.SelectedConstructionId);

    private void ClearDraft()
    {
        Game.CancelSeabedPlacement();
        Game.CancelAlicePlacement();
        Game.SuspendCaribbeanPlacement();
        Game.SuspendDivinePlacement();
        Game.CancelWaterTowerPlacement();
        Game.CancelGreenRicePlacement();
        Game.CancelLahmPlacement();
        Game.CancelSpringPlacement();
        movingStructure = null;
        stockPlacement = null;
        placing = false;
        selected = null;
        placementFlipped = false;
        editDialog = EditDialog.None;
        focusedEditTool = null;
    }

    private bool BeginMoveObject(Tile tile)
    {
        if (!Game.CanMoveStructure(tile)) return false;
        selected = movingStructure = Game.ResolveSite(tile);
        focusedEditTool = null;
        placementFlipped = Game.IsFlipped(tile);
        placing = true;
        return true;
    }

    private bool PlacementValid(Tile tile, CatalogItem item)
    {
        if (candyToDrop != 0) return Game.CanPlaceCandy(candyToDrop, tile);
        var current = (Game, Game.Revision, movingStructure, tile, item.Id, placementFlipped, stockPlacement.HasValue);
        if (checkedPlacement != current)
        {
            validPlacement = Game.CanPreviewPlacement(movingStructure,tile,item.Id,placementFlipped,stockPlacement.HasValue);
            checkedPlacement = current;
        }
        return validPlacement;
    }

    // EditMenuLayer.attach uses bottom-centred 62px controls spaced by one button width.
    internal Rect EditToolRect(int index)
    {
        if (selected is not {} tile) return default;
        var item = PlacementItem();
        Vector2 foot = MapToScreen(PlacementFoot(tile, item));
        int height = item != null ?
            content.Catalog.Structure(item.Id,movingStructure is {} original ? Game.GetUpgradeLevel(original) : stockPlacement?.Grade ?? 0)?.Source.Height ?? 0 : 0;
        height = (int)MathF.Round(height * ManorZoom);
        int count = ShowStoreAllTool ? 5 : ShowStoreTool ? 4 : 3;
        Rect view = SafeUiViewport(MapViewport);
        int bottom = view.Y + view.Height - 62;
        int x = Math.Clamp((int)MathF.Round(foot.X) - 93, view.X, Math.Max(view.X, view.X + view.Width - count * 62));
        int y = foot.Y >= bottom ? (int)foot.Y - height - scene.TileHeight - 62 :
            (int)foot.Y + scene.TileHeight;
        return new(x + index * 62, Math.Clamp(y, view.Y, Math.Max(view.Y, bottom)), 62, 62);
    }

    private bool ShowStoreTool => movingStructure is {} source && Game.ShowsStorageTool(source);
    private bool ShowStoreAllTool => ShowStoreTool && Game.Level >= 5 && PlacementItem()?.Field("limit_count") == 0;
    private bool ToolVisible(int index) => index switch {
        0 => true,
        1 => candyToDrop != 0 || PlacementItem() is {} item && (FarmGame.AllowsFlip(item) || FarmGame.IsCrossing(item.Id)),
        2 => true,
        3 => ShowStoreTool,
        4 => ShowStoreAllTool,
        _ => false
    };
    private void FlipEdit()
    {
        if (!ToolVisible(1)) return;
        PlayFarmSound(39);
        placementErrorUntil = 0;
        placementFlipped = !placementFlipped;
    }

    private string EditText(string key) => content.Strings("EditStrings")[key];

    private void AskEdit(EditDialog action)
    {
        bool storing = action is EditDialog.Store or EditDialog.StoreAll;
        PlayFarmSound(storing ? 40 : 38);
        if (action == EditDialog.Delete && NeedsAbandonConfirmation)
        {
            var (dialog, warning) = Game.PlacingRoyalShellPrize ? (EditDialog.AbandonRoyalShell, "CANCEL_ACTIVITY_GIFT_WARNING") :
                Game.PlacingDivinePrize ? (EditDialog.AbandonDivine, "DIVINE_OBJECT_DELETE") :
                (EditDialog.AbandonCaribbean, "CANCEL_EXCHANGE_HINT");
            editPrompt = ResidentMessageBox.Confirm(EditText(warning));
            editDialog = dialog;
            return;
        }
        if (movingStructure is not {} source || PlacementItem() is not {} item)
        {
            if (action == EditDialog.Delete) CancelPlacement();
            return;
        }
        if (action == EditDialog.Delete && !Game.CanDiscardStructure(source)) { ClearDraft(); return; }
        bool house = item.Type == 5;
        if (storing && !(action == EditDialog.StoreAll ? Game.CanStoreAllOfKind(source) : Game.CanStoreStructure(source)))
        {
            bool missing = Game.OwnedCount(house ? FarmGame.HouseWarehouseId : FarmGame.GoodsWarehouseId) == 0;
            string reason = missing ? EditText(house ? "NO_HOUSE_STORAGE" : "NO_STORAGE") :
                house ? "房屋仓库已满" : "这个物件现在无法收纳。";
            editPrompt = ResidentMessageBox.Notice(reason);
            editDialog = missing && action == EditDialog.StoreAll ? EditDialog.LocateWarehouse : EditDialog.Message;
            return;
        }
        string key = action switch
        {
            EditDialog.Delete => "REMOVE_BUILDING_CONTENT",
            EditDialog.StoreAll => house ? "ONE_KEY_MOVE_HOUSE_WARNING" : "ONE_KEY_MOVE_GOODS_WARNING",
            _ => house ? "MOVE_HOUSE_WARNING" : "MOVE_GOODS_WARNING"
        };
        editPrompt = ResidentMessageBox.Confirm(EditText(key).Replace("%@", item.Name));
        editDialog = action;
    }

    private void AnswerEdit(bool ok)
    {
        var action = editDialog;
        editDialog = EditDialog.None;
        editPrompt = null;
        if (action is EditDialog.AbandonCaribbean or EditDialog.AbandonRoyalShell or EditDialog.AbandonDivine)
        {
            bool discarded = ok && action switch
            {
                EditDialog.AbandonDivine => Game.AbandonDivinePlacement(),
                EditDialog.AbandonRoyalShell => Game.AbandonRoyalShellPrize(),
                _ => Game.AbandonCaribbeanPlacement()
            };
            if (discarded)
            {
                if (action == EditDialog.AbandonDivine) AdvanceDivinePayout();
                else CancelPlacement();
                SaveProgress();
            }
            return;
        }
        if (!ok || movingStructure is not {} source) return;
        if (action == EditDialog.LocateWarehouse)
        {
            int warehouse = PlacementItem()?.Type == 5 ? FarmGame.HouseWarehouseId : FarmGame.GoodsWarehouseId;
            ClearDraft();
            ToggleEdit();
            OpenStoreItem(warehouse);
            return;
        }
        if (action == EditDialog.StoreAll)
        {
            bulkStoreId = Game.GetStructureId(source);
            bulkStoreElapsed = 0;
            foreach (Tile site in Game.PlanStoreAllOfKind(source)) bulkStoreSites.Enqueue(site);
            if (StoringEditObjects) PlayFarmSound(37);
            ClearDraft();
            return;
        }
        if (action == EditDialog.Store && Game.StoreStructure(source,CurrentTime) ||
            action == EditDialog.Delete && Game.DiscardStructure(source,CurrentTime))
        {
            buildingAnimationStarts.Remove(source);
            ClearDraft();
            SaveProgress();
        }
    }

    private void UpdateBulkStorage(double elapsed, DateTimeOffset now)
    {
        if (!StoringEditObjects) return;
        if (!editing || page != Page.Manor || farmAudioSuspended)
        {
            bulkStoreSites.Clear();
            return;
        }
        const double interval = 1.0 / 24;
        bulkStoreElapsed += elapsed;
        while (bulkStoreElapsed >= interval && bulkStoreSites.TryDequeue(out Tile site))
        {
            bulkStoreElapsed -= interval;
            if (Game.StoreNextOfKind(site, bulkStoreId, now)) buildingAnimationStarts.Remove(site);
            else bulkStoreSites.Clear();
        }
    }

    private void PrepareEditDrag(Vector2 p)
    {
        dragSource = null;
        if (StoringEditObjects) return;
        if (stockOpen) return;
        if (!editing || editDialog != EditDialog.None) return;
        if (EditingObject)
            for (int i = 0; i < EditTools.Length; i++)
                if (ToolVisible(i) && ManorHud.Inside(EditToolRect(i), p))
                {
                    pressedEditTool = i;
                    return;
                }
        if (!ManorHud.Inside(VisibleMapBounds(), ScreenToMap(p)) ||
            !placing && (ManorHud.Inside(MoveSign,p) || ManorHud.Inside(ReturnSign,p))) return;
        p = ScreenToMap(p);
        var tile = scene.Pick(p + camera);
        var site = !placing ? PickMapSite(p, tile) : tile;
        if (placing && selected is {} draft)
        {
            // Porter.touchBegan: tests the occupied diamonds, not the rectangle of the artwork.
            if (PlacementItem() is not {} item || !RememberPlacementCell(draft, tile, item, placementFlipped)) return;
            dragSource = draft;
            grabOffset = ToScreen(draft) - p;
        }
        else if (!placing && Game.CanMoveStructure(site))
        {
            dragSource = site;
            grabOffset = ToScreen(site) - p;
            if (ManorCatalog.Default.FindItem(Game.GetStructureId(site)) is {} placed)
                RememberPlacementCell(site, tile, placed, Game.IsFlipped(site));
        }
    }

    private bool RememberPlacementCell(Tile front, Tile touch, CatalogItem item, bool flipped)
    {
        int cell = Array.IndexOf(Game.Map.Footprint(front, item, flipped), touch);
        if (cell < 0) return false;
        int height = Math.Max(1, flipped ? item.SizeY : item.SizeX);
        placementReference = (cell / height, cell % height);
        return true;
    }

    private bool DragEdit(Vector2 p)
    {
        if (StoringEditObjects) return true;
        if (stockOpen) return true;
        if (!editing) return false;
        if (editDialog != EditDialog.None) return true;
        if (dragSource is not {} start) return false;
        if (!drag && Vector2.DistanceSquared(pressPoint,p) < 49) return true;
        if (!placing && !BeginMoveObject(start)) return false;
        drag = true;
        p = ScreenToMap(p);
        if (!ManorHud.Inside(VisibleMapBounds(), p)) return true;
        placementErrorUntil = 0;
        var target = PlacementItem() is {} item && FarmGame.IsCrossing(item.Id)
            ? PlacementFront(scene.Pick(p + camera)) : scene.Pick(p + camera + grabOffset);
        if (Game.Map.Contains(target)) selected = target;
        return true;
    }

    private bool HandleEditToolsTap(Vector2 p)
    {
        if (stockOpen) return true;
        if (StoringEditObjects)
        {
            if (ManorHud.Inside(ReturnSign,p)) ToggleEdit();
            return true;
        }
        if (editDialog != EditDialog.None && editPrompt != null)
        {
            bool locate = editDialog == EditDialog.LocateWarehouse;
            if (locate) p = (p - new Vector2(512,384)) / 1.2f + new Vector2(512,384);
            if (editPrompt.Tap(p) is {} accepted) AnswerEdit(locate || accepted);
            return true;
        }
        focusedEditTool = null;
        if (!placing)
        {
            if (ManorHud.Inside(MoveSign,p)) { roadHighlight = !roadHighlight; PlayFarmSound(roadHighlight ? 38 : 37); return true; }
            if (ManorHud.Inside(ReturnSign,p)) { ToggleEdit(); return true; }
            return false;
        }
        if (selected is not {} front) return false;
        for (int i = 0; i < EditTools.Length; ++i)
        {
            if (!ToolVisible(i) || !ManorHud.Inside(EditToolRect(i),p)) continue;
            UseEditTool(i, front);
            return true;
        }
        if (movingStructure.HasValue && UpgradePrice() > 0 && ManorHud.Inside(UpgradeButton,p)) { UpgradeSelected(); return true; }
        p = ScreenToMap(p);
        if (!ManorHud.Inside(VisibleMapBounds(), p)) return true;
        // A tap starting on the draft is the original quickFinish, including repeat placements.
        if (dragSource == front) PlaceAt(front);
        else FocusPlacementTile(scene.Pick(p + camera));
        return true;
    }

    private void FocusPlacementAtViewCenter() => FocusPlacementTile(ViewCenterTile());

    private void FocusPlacementTile(Tile target)
    {
        if (PlacementItem() is {} item)
        {
            placementReference = ((placementFlipped ? item.SizeX : item.SizeY) / 2,
                (placementFlipped ? item.SizeY : item.SizeX) / 2);
            target = PlacementFront(target);
        }
        if (!Game.Map.Contains(target)) return;
        placementErrorUntil = 0;
        selected = target;
    }

    private void UseEditTool(int index, Tile tile)
    {
        switch (index)
        {
            case 0: PlaceAt(tile); break;
            case 1: FlipEdit(); break;
            case 2: AskEdit(EditDialog.Delete); break;
            case 3: AskEdit(EditDialog.Store); break;
            case 4: AskEdit(EditDialog.StoreAll); break;
        }
    }

    private bool HandleEditToolsKey(KeyCode key)
    {
        if (stockOpen) return StockKey(key);
        if (StoringEditObjects)
        {
            if (key is KeyCode.Escape or KeyCode.Back) ToggleEdit();
            return true;
        }
        if (editDialog != EditDialog.None && editPrompt != null)
        {
            if (editPrompt.Key(key) is {} accepted)
                AnswerEdit(accepted || editDialog == EditDialog.LocateWarehouse && key is KeyCode.Return or KeyCode.Space);
            return true;
        }
        if (key == (KeyCode)'I' && !placing && Game.OwnedCount(14152) > 0) { OpenNativeStock(14152); return true; }
        if (!placing && key is KeyCode.Space or KeyCode.Return)
        {
            UseMapFocus();
            return true;
        }
        if (!placing) return false;
        if (placementSource is PlacementSource.Warehouse or PlacementSource.Inventory &&
            key is KeyCode.Escape or KeyCode.Back) { AskEdit(EditDialog.Delete); return true; }
        if (key == (KeyCode)'X') { FlipEdit(); return true; }
        if (key == (KeyCode)'K' && ShowStoreTool) { AskEdit(EditDialog.Store); return true; }
        if (key == (KeyCode)'L' && ShowStoreAllTool) { AskEdit(EditDialog.StoreAll); return true; }
        if (key == KeyCode.Tab && ShowStoreAllTool)
        {
            int index = focusedEditTool ?? 0;
            do { index = (index + 1) % EditTools.Length; } while (!ToolVisible(index));
            focusedEditTool = index;
            return true;
        }
        if (key is KeyCode.Space or KeyCode.Return)
        {
            if (selected is not {} preview || !IsMapFocusVisible(ToScreen(preview))) FocusPlacementAtViewCenter();
            if (selected is {} tile) UseEditTool(focusedEditTool is {} i && ToolVisible(i) ? i : 0, tile);
            return true;
        }
        return false;
    }

    private void DrawPlacementPreview(DrawingContext g, Tile tile, CatalogItem item)
    {
        Color color = PlacementValid(tile,item) ? new Color(0,255,255) : new Color(255,0,0);
        g.PushState();
        g.ClipRect(VisibleMapBounds());
        DrawPlacementOutline(g,Game.Map.Footprint(tile,item,placementFlipped),color);
        if (!NightScene) DrawEditDraft(g,tile,item);
        g.PopState();
    }

    private void DrawEditTools(DrawingContext g)
    {
        if (stockOpen) { DrawWarehouse(g); return; }
        if (!placing)
        {
            g.DrawImage(content.Picture(roadHighlight ? "EditOff" : "EditOn"),MoveSign.X,MoveSign.Y);
            g.DrawImage(content.Picture("EditBack"),ReturnSign.X,ReturnSign.Y);
            return;
        }
        if (selected == null || PlacementItem() == null) return;
        for (int i=0; i<EditTools.Length; ++i)
        {
            if (!ToolVisible(i)) continue;
            var rect = EditToolRect(i);
            g.DrawImage(content.Picture(EditTools[i]),rect.X,rect.Y);
            if (focusedEditTool == i) { g.Color = ManorHud.Cream; g.DrawRect(rect.X+1,rect.Y+1,rect.Width-2,rect.Height-2); }
        }
        if (movingStructure.HasValue && UpgradePrice() > 0) g.DrawImage(content.Picture("EditUpgrade"),UpgradeButton.X,UpgradeButton.Y);
        if (editDialog == EditDialog.None || editPrompt == null) return;
        ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
        if (editDialog == EditDialog.LocateWarehouse)
        {
            var scale = Transform2D.Identity;
            scale.M00 = scale.M11 = 1.2f;
            scale.M02 = 512 * (1 - scale.M00);
            scale.M12 = 384 * (1 - scale.M11);
            g.PushTransform(scale);
        }
        editPrompt.Draw(g,hud,content);
        if (editDialog == EditDialog.LocateWarehouse) g.PopTransform();
    }

    private Vector2 PlacementFoot(Tile site, CatalogItem? item) =>
        item != null && FarmGame.UsesResidentPlacement(item.Id) ? scene.BedFoot(site) - camera :
            ToScreen(site) + new Vector2(0, scene.TileHeight * .5f);

    // Porter.calcBaseTile projects from the grabbed cell to the front. A tap on empty ground
    // selects the footprint's centre as the reference for the next placement.
    private Tile PlacementFront(Tile touch)
    {
        var (refX, refY) = placementReference;
        return PlacementGrid.Front(touch, refX, refY);
    }

    private void DrawCrossingGuides(DrawingContext g, CatalogItem item)
    {
        if (item.Id is not (FarmGame.FirstBridgeId or FarmGame.HighlandStepsId) || content.Catalog.World(item.Id) is not {} art) return;
        g.PushState();
        g.ColorizeImages = true;
        g.Color = new Color(0,255,255,192);
        void GuideAt(Tile site)
        {
            var bounds = StructureBounds(art, scene.BedFoot(site) - camera, BuildingAnchor(item), false);
            g.DrawImage(content.Picture(art.Id), bounds, art.Source);
        }
        if (item.Id == FarmGame.FirstBridgeId && scene.FirstBridge is {} bridge) GuideAt(bridge.Front);
        else if (item.Id == FarmGame.HighlandStepsId)
            foreach (var site in FarmGame.HighlandStepSites)
                if (scene.Map.Contains(site) && !Game.IsCrossingGuideOccupied(site)) GuideAt(site);
        g.PopState();
    }

    private void DrawEditDraft(DrawingContext g,Tile tile,CatalogItem item)
    {
        var foot = PlacementFoot(tile, item);
        bool buying = !movingStructure.HasValue && !stockPlacement.HasValue &&
            (FarmGame.UsesResidentPlacement(item.Id) || FarmGame.IsCrossing(item.Id));
        var preview = candyToDrop != 0 ? content.Catalog.World(candyToDrop) :
            buying ? content.Catalog.Structure(item.Id, 0) : null;
        // Porter.setSpriteColor: (0x2f5cc) tints both the base and the animated sprite.
        g.PushState();
        g.ColorizeImages = true;
        g.Color = PlacementValid(tile,item) ? new Color(0,255,255,192) : new Color(255,0,0,192);
        if (preview is {} sprite)
        {
            if (candyToDrop != 0) DrawAtFoot(g, sprite, ToScreen(tile), 1, placementFlipped);
            else DrawBuildingPreview(g, item, sprite, foot, placementFlipped);
        }
        else if (movingStructure is {} source)
            DrawBed(g,new(source,foot + camera,0),CurrentTime,roadLayer:true,draft:true);
        else if (content.Catalog.Structure(item.Id,stockPlacement?.Grade ?? 0) is {} image)
            DrawPlacedStructure(g,item,image,foot,placementFlipped,stockPlacement?.Grade ?? 0,tile,preview:true);
        g.PopState();
    }

    private void DrawPlacementOutline(DrawingContext g, Tile[] cells, Color color)
    {
        g.Color = color;
        foreach (Tile cell in cells)
        {
            Vector2 p = ToScreen(cell);
            for (int dx = -1; dx <= 1; dx += 2)
                for (int dy = -1; dy <= 1; dy += 2)
                {
                    if (Array.IndexOf(cells,FarmMap.Neighbor(cell,dx,dy)) >= 0) continue;
                    int x = (int)p.X, y = (int)p.Y;
                    for (int line = -2; line <= 2; ++line)
                        g.DrawLine(x + dx * scene.TileWidth / 2,y + line,x,y + dy * scene.TileHeight / 2 + line);
                }
        }
    }
}
