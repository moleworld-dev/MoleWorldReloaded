using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private bool stockOpen, stockNoWorker;
    private int stockBuilding, stockFocus;
    private readonly ManorListScroll stockList = new(new(ListLeft, ListTop, 325, Height - ListTop));
    private StoredStructure? stockPlacement;
    private StoredStack[] stockRows = [];
    private int StockRowHeight => stockBuilding == 16059 ? RowHeight : 192;
    internal bool InPhysicalStock => stockOpen;

    private void OpenNativeStock(int building)
    {
        stockBuilding = building;
        stockRows = Game.WarehouseContents(building);
        stockFocus = 0;
        stockList.SetContentLength(stockRows.Length * StockRowHeight);
        stockList.SetRows(stockRows.Length, StockRowHeight, i => ManorCatalog.Default.FindItem(stockRows[i].Id)!.Name, SelectStockRow);
        stockList.ScrollTo(0);
        stockNoWorker = false;
        stockOpen = true;
    }

    private void BeginStockPlacement(StoredStack row, PlacementSource source = PlacementSource.Single)
    {
        BeginEdit(false, source);
        stockPlacement = Game.StoredStructures.First(s => s.Id == row.Id && s.Grade == row.Grade);
        placementFlipped = stockPlacement.Value.Flipped;
        FocusPlacementAtViewCenter();
        placing = true;
    }

    private void CancelPlacement()
    {
        // EditMenuLayer.onButtonDeleteSelected: (0x5121c) goes back to the corresponding
        // warehouse in mode 7. Rebuild the list because earlier copies may already be on the map.
        var source = placementSource;
        ToggleEdit();
        if (source == PlacementSource.Warehouse) OpenNativeStock(stockBuilding);
        if (source == PlacementSource.Inventory)
        {
            store.OpenInventory(Game);
            page = Page.Shop;
        }
    }

    private void SelectStockRow(int index)
    {
        var row = stockRows[index];
        if (Game.NeedsWorkerToRetrieve(ManorCatalog.Default.FindItem(row.Id)!)) { stockNoWorker = true; return; }
        PlayFarmSound(36);
        BeginStockPlacement(row, PlacementSource.Warehouse);
    }

    private void CloseStock() { PlayFarmSound(38); stockOpen = false; }
    private void CloseStockNotice() => stockNoWorker = stockOpen = false;

    private bool StockKey(KeyCode key)
    {
        if (stockNoWorker)
        {
            if (key is KeyCode.Escape or KeyCode.Back or KeyCode.Space or KeyCode.Return) CloseStockNotice();
            return true;
        }
        if (key is KeyCode.Escape or KeyCode.Back) { CloseStock(); return true; }
        if (stockRows.Length == 0) return true;
        if (key is KeyCode.Space or KeyCode.Return) SelectStockRow(stockFocus);
        if (key is KeyCode.Down or KeyCode.Up)
        {
            stockFocus = Math.Clamp(stockFocus + (key == KeyCode.Up ? -1 : 1),0,stockRows.Length - 1);
            stockList.ScrollTo(stockFocus * StockRowHeight);
        }
        return true;
    }

    private void DrawWarehouse(DrawingContext g)
    {
        BeginManorSidePane(g, 697);
        g.DrawImage(content.Picture("FieldEdge"),FieldLeft,0);
        stockList.Draw(g, DrawWarehouseRows);
        g.DrawImage(content.Picture("FieldHeader"),697,0);
        var titleImage = content.Picture(stockBuilding == 16059 ? "EditHouseStock" : "EditStock");
        g.DrawImage(titleImage,841-titleImage.Width/2,41-titleImage.Height/2);
        g.DrawImage(content.Picture("FieldClose"),FieldClose.X,FieldClose.Y);
        g.PopState();
        if (stockNoWorker)
        {
            ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
            g.DrawImage(content.Picture("TravelMessage"),309,240);
            hud.Wrap(g,FieldString("NO_IDLE_FARMER"),new(375,286,290,127),20,ManorHud.Cream);
            g.DrawImage(content.Picture("TravelConfirm"),459,438);
        }
    }

    private static readonly Color StockQuantityColor = new(255,255,204);

    private void DrawWarehouseRows(DrawingContext g)
    {
        float offset = stockList.Offset;
        int rowHeight = StockRowHeight;
        for (int i = (int)(offset / rowHeight); i < stockRows.Length; i++)
        {
            int bottom = ListTop + (i + 1) * rowHeight;
            if (bottom - rowHeight - offset >= Height) break;
            var row = stockRows[i];
            var item = ManorCatalog.Default.FindItem(row.Id)!;
            if (stockBuilding == FarmGame.HouseWarehouseId) DrawStoredHouse(g, row, item, bottom);
            else DrawStoredGoods(g, row, item, bottom);
        }
    }

    private void DrawStoredHouse(DrawingContext g, StoredStack row, CatalogItem item, int bottom)
    {
        int cy = bottom - RowHeight / 2, left = ListLeft + 104, right = ListLeft + 254;
        FieldArt(g,"Item",left,cy);
        FieldArt(g,"Stats",right,cy);
        var card = content.Picture("FieldItem");
        if (content.Catalog.Structure(item.Id,row.Grade) is {} house)
        {
            float width = (float)house.Source.Width / card.Width;
            float scale = width > .9f ? .85f / Math.Max(width,(float)house.Source.Height / card.Height) : 1;
            int w = (int)MathF.Round(house.Source.Width * scale), h = (int)MathF.Round(house.Source.Height * scale);
            house.Draw(g,content,new(left-w/2,cy+(int)MathF.Round(card.Height*.05f)-h/2,w,h));
        }
        FieldLabel(g,item.Name,left,cy-(int)MathF.Round(card.Height*.35f),new Color(102,0,0));
        FieldLabel(g,"X " + row.Count,right-35,cy,StockQuantityColor,false);
    }

    private void DrawStoredGoods(DrawingContext g, StoredStack row, CatalogItem item, int bottom)
    {
        g.DrawImage(content.Picture("FieldItem"), ListLeft+15,bottom-184,176,187);
        FieldArt(g,"Stats",ListLeft+255,bottom-90);
        FieldIcon(g,item.Id,ListLeft+103,bottom-82,130);
        FieldLabel(g,item.Name,ListLeft+102,bottom-155,new Color(102,0,0));
        hud.Text(g,"X",ListLeft+215,bottom-94-hud.LineHeight(30)/2,30,StockQuantityColor);
        hud.Text(g,row.Count.ToString(),ListLeft+235,bottom-94-hud.LineHeight(30)/2,30,StockQuantityColor);
    }
}
