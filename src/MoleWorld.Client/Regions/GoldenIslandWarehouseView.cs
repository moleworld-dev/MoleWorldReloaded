using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine;
using WindEngine.UI.Layout;
using Vector2=System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private enum IslandWarehousePage { Closed,Building,Stock,Sale }
    private IslandWarehousePage warehousePage;
    private KeyValuePair<int,int>[] warehouseRows=[];
    private readonly Dictionary<int,int> saleBasket=[];
    private int warehouseFocus;
    private readonly ManorListScroll warehouseStock = new(new(699, 100, 325, ManorApp.Height - 100));
    private readonly ManorListScroll warehouseSales = new(new(0, 539, ManorApp.Width, ManorApp.Height - 539),
        orientation: UiOrientation.Horizontal);
    internal bool InIslandWarehouse => warehousePage!=IslandWarehousePage.Closed;
    private int SaleOrigin => 10+Math.Max(0,(width-warehouseRows.Length*209)/2);
    private ManorListScroll? ActiveWarehouseList => warehousePage switch
    {
        IslandWarehousePage.Stock => warehouseStock,
        IslandWarehousePage.Sale => warehouseSales,
        _ => null
    };

    private bool TapIslandWarehouseBody(Vector2 world,IslandObject? front)
    {
        if(!game.HasIslandWarehouse)return false;
        var warehouse=game.State.Decor.FirstOrDefault(d=>d.Id==32021);
        if(warehouse==null)return false;
        var image=DecorImage(32021,warehouse.Site);
        if(front?.Depth>image.Depth || !ManorHud.Inside(image.Bounds(warehouse.Site,game.EditFlip(image.Target)),world))return false;
        playUi(32);ShowIslandWarehouse(IslandWarehousePage.Building);return true;
    }

    private void ShowIslandWarehouse(IslandWarehousePage page)
    {
        warehousePage=page; warehouseFocus=0;saleBasket.Clear();
        warehouseRows=game.WarehouseStock.Where(p=>p.Value>0 && (page!=IslandWarehousePage.Sale || game.IslandReclaimPrice(p.Key)>0))
            .OrderBy(p=>p.Key).ToArray();
        if (ActiveWarehouseList is {} list)
        {
            list.SetContentLength(page == IslandWarehousePage.Stock ? warehouseRows.Length * 192 : 10 + warehouseRows.Length * 209);
            list.ScrollTo(0);
        }
    }

    private void PickWarehouseRow(int i)
    {
        if(i<0 || i>=warehouseRows.Length)return;
        var row=warehouseRows[i];
        editSite=IslandPick(camera+ViewportCenter);
        editImage=DecorImage(row.Key,editSite);editFlip=false;follow=false;
        warehousePage=IslandWarehousePage.Closed;editMode=placingFromWarehouse=true;roadOnly=false;
        playUi(36);
    }

    private void ChangeIslandSale(int i,int n)
    {
        if(i<0 || i>=warehouseRows.Length)return;
        var p=warehouseRows[i];int count=Math.Clamp(saleBasket.GetValueOrDefault(p.Key)+n,0,p.Value);
        if(count==0)saleBasket.Remove(p.Key);else saleBasket[p.Key]=count;
    }

    private bool AllSelected => warehouseRows.Length>0 && warehouseRows.All(p=>saleBasket.GetValueOrDefault(p.Key)==p.Value);

    private void AddWarehouseControls(Action<Rect, string, Action> add)
    {
        if (warehousePage == IslandWarehousePage.Sale)
        {
            add(new(950, 447, 69, 69), "关闭", CloseWarehouse);
            add(new(480, 454, 132, 52), "出售", SellWarehouseGoods);
            add(new(340, 461, 118, 46), "全选", ToggleAllWarehouseGoods);
            return;
        }
        add = AddSidePanelControls(add, 683, "关闭仓库", CloseWarehouse);
        add(new(945, 10, 69, 69), "关闭", CloseWarehouse);
        if (warehousePage != IslandWarehousePage.Building) return;
        add(new(773, 553, 163, 52), "查看库存", () => OpenWarehousePage(IslandWarehousePage.Stock));
        add(new(773, 631, 163, 52), "出售库存", () => OpenWarehousePage(IslandWarehousePage.Sale));
    }

    private void OpenWarehousePage(IslandWarehousePage page) { playUi(32); ShowIslandWarehouse(page); }
    private void CloseWarehouse() { ShowIslandWarehouse(IslandWarehousePage.Closed); playUi(38); }

    private void SellWarehouseGoods()
    {
        if (game.SellIslandGoods(saleBasket) > 0) ShowIslandWarehouse(IslandWarehousePage.Closed);
        else playUi(58);
    }

    private void ToggleAllWarehouseGoods()
    {
        bool allSelected = AllSelected;
        saleBasket.Clear();
        if (!allSelected) foreach (var row in warehouseRows) saleBasket.Add(row.Key, row.Value);
    }

    private void TapWarehouse(Vector2 p)
    {
        if(warehousePage==IslandWarehousePage.Sale)
        {
            p.X += warehouseSales.Offset;
            if(p.Y<712 || p.Y>764 || p.X<SaleOrigin)return;
            int offset=(int)p.X-SaleOrigin, local=offset%209;
            if(local is >=29 and <81)ChangeIslandSale(offset/209,-1);
            if(local is >=134 and <186)ChangeIslandSale(offset/209,1);
            return;
        }
        if (warehousePage == IslandWarehousePage.Stock && ManorHud.Inside(warehouseStock.InputBounds, p))
            PickWarehouseRow((int)(warehouseStock.Offset + p.Y - 100) / 192);
    }

    private void KeyWarehouse(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back) { CloseWarehouse(); return; }
        bool accept=key is KeyCode.Space or KeyCode.Return;
        if(warehousePage==IslandWarehousePage.Building)
        {
            if(key is KeyCode.Up or KeyCode.Down)warehouseFocus=1-warehouseFocus;
            if (accept) OpenWarehousePage(warehouseFocus == 0 ? IslandWarehousePage.Stock : IslandWarehousePage.Sale);
        }
        else
        {
            int step=key is KeyCode.Down or KeyCode.Right?1:key is KeyCode.Up or KeyCode.Left?-1:0;
            if(step!=0 && warehouseRows.Length>0)
            {
                warehouseFocus=Math.Clamp(warehouseFocus+step,0,warehouseRows.Length-1);
                ActiveWarehouseList?.ScrollTo(warehouseFocus * (warehousePage == IslandWarehousePage.Stock ? 192 : 209));
            }
            if(warehousePage==IslandWarehousePage.Stock && accept)PickWarehouseRow(warehouseFocus);
            else if(warehousePage==IslandWarehousePage.Sale)
            {
                if(key==KeyCode.Space)ChangeIslandSale(warehouseFocus,1);
                if(key==KeyCode.Delete)ChangeIslandSale(warehouseFocus,-1);
                if(key==KeyCode.Return)SellWarehouseGoods();
            }
        }
    }

    private void CenterImage(DrawingContext g,string art,int x,int y)
    {
        var pic=content.Picture(art);g.DrawImage(pic,x-pic.Width/2,y-pic.Height/2);
    }

    private void WarehouseIcon(DrawingContext g,int id,int x,int y,int size)
    {
        var pic=content.Picture(game.Decor(id).Art);
        float scale=Math.Min(1f,size/(float)Math.Max(pic.Width,pic.Height));
        int w=(int)Math.Round(pic.Width*scale),h=(int)Math.Round(pic.Height*scale);
        g.DrawImage(pic,x-w/2,y-h/2,w,h);
    }

    private void DrawIslandWarehouse(DrawingContext g,ManorHud hud)
    {
        var brown=new Color(102,0,0);
        var cream=new Color(255,255,204);
        if(warehousePage==IslandWarehousePage.Sale)
        {
            ManorHud.ShadeViewport(g, new Color(20, 20, 20, 200));
            g.SetColor(new Color(239,170,66));g.FillRect(Viewport.X,441,Viewport.Width,327);
            g.DrawImage(content.Picture("BuildingHeader"),0,441,1280,81);
            g.DrawImage(content.Picture("BuildingOscar"),0,145);
            g.DrawImage(content.Picture("BuildingSelectAll"),400,467);
            g.DrawImage(content.Picture("BuildingCheckBox"),340,461);
            if(AllSelected)g.DrawImage(content.Picture("BuildingCheck"),340,467);
            g.DrawImage(content.Picture("BuildingSale"),480,454);
            g.DrawImage(content.Picture("IpadButtonClose"),950,447);
            hud.Text(g,EditText("JUNK_SHOP_TOTALPRICE"),640,495-hud.LineHeight(30),30,brown);
            var coin=content.Picture("HudGold");g.DrawImage(coin,712,495-coin.Height);
            long quote=saleBasket.Sum(p=>(long)p.Value*game.IslandReclaimPrice(p.Key));
            hud.Text(g,quote.ToString(),750,495-hud.LineHeight(30),30,brown);
            warehouseSales.Draw(g, graphics => DrawIslandWarehouseSales(graphics, hud, brown));
            return;
        }
        BeginSidePanel(g, 697);
        g.DrawImage(content.Picture("FieldEdge"),683,0);
        if(warehousePage==IslandWarehousePage.Building)
        {
            g.DrawImage(content.Picture("FieldInfo"),721,57);
            ShopLabel(g,hud,EditName(32021),854,72,cream);
            WarehouseIcon(g,32021,854,234,content.Picture("FieldInfo").Width);
            g.DrawImage(content.Picture("FieldNote"),722,381);
            hud.Wrap(g,EditText("warehouse_note"),new(741,400,230,121),18,cream);
            CenterImage(g,"BuildingWarehouse",854,579);CenterImage(g,"BuildingReclaim",854,657);
        }
        else
        {
            warehouseStock.Draw(g, graphics => DrawIslandWarehouseStock(graphics, hud, brown, cream));
            g.DrawImage(content.Picture("FieldHeader"),697,0);CenterImage(g,"EditStock",841,41);
        }
        g.DrawImage(content.Picture("FieldClose"),945,10);
        g.PopState();
    }

    private void DrawIslandWarehouseSales(DrawingContext g, ManorHud hud, Color brown)
    {
        float offset = warehouseSales.Offset;
        for (int i = 0; i < warehouseRows.Length; i++)
        {
            int x = SaleOrigin + i * 209;
            if (x + 209 < offset || x >= width + offset) continue;
            var row = warehouseRows[i];
            CenterImage(g, "FieldItem", x+105, height-153);
            WarehouseIcon(g, row.Key, x+105,height-144,120);
            ShopLabel(g,hud,EditName(row.Key),x+112,height-210,brown);
            ShopLabel(g,hud,"X"+row.Value,x+125,height-84,brown);
            g.DrawImage(content.Picture("BuildingNumber"),x+74,height-56);
            g.DrawImage(content.Picture("BuildingMinus"),x+29,height-56);
            g.DrawImage(content.Picture("BuildingAdd"),x+134,height-56);
            ShopLabel(g,hud,saleBasket.GetValueOrDefault(row.Key).ToString(),x+110,height-30,brown);
        }
    }

    private void DrawIslandWarehouseStock(DrawingContext g, ManorHud hud, Color brown, Color cream)
    {
        float offset = warehouseStock.Offset;
        for (int i = (int)(offset / 192); i < warehouseRows.Length; i++)
        {
            int bottom = 100 + (i + 1) * 192;
            if (bottom - 192 - offset >= height) break;
            var row = warehouseRows[i];
            g.DrawImage(content.Picture("FieldItem"),714,bottom-184,176,187);
            CenterImage(g,"FieldStats",954,bottom-90);
            WarehouseIcon(g,row.Key,802,bottom-82,130);
            ShopLabel(g,hud,EditName(row.Key),801,bottom-155,brown);
            hud.Text(g,"X",914,bottom-94-hud.LineHeight(30)/2,30,cream);
            hud.Text(g,row.Value.ToString(),934,bottom-94-hud.LineHeight(30)/2,30,cream);
        }
    }
}
