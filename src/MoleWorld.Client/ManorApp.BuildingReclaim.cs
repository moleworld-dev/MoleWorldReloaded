using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Layout;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private bool buildingReclaimOpen;
    private KeyValuePair<int,int>[] reclaimRows = [];
    private readonly Dictionary<int,int> reclaimBasket = [];
    private int reclaimFocus;
    private readonly ManorListScroll reclaimList = new(new(0, 539, Width, Height - 539), orientation: UiOrientation.Horizontal);
    private bool reclaimKeys;
    private Vector2 reclaimSource, reclaimAwardPosition;
    private int reclaimAward;
    private double reclaimAwardTime;
    internal bool InBuildingReclaim => InBuildingInfo && buildingReclaimOpen;
    private const int ReclaimCellWidth = 209;

    private void OpenBuildingReclaim(Vector2 source)
    {
        reclaimRows = Game.ReclaimableGoods().OrderBy(entry => entry.Key).ToArray();
        reclaimBasket.Clear();
        reclaimFocus = 0;
        reclaimList.SetContentLength(10 + reclaimRows.Length * ReclaimCellWidth);
        reclaimList.SetButtons(Enumerable.Range(0, reclaimRows.Length).SelectMany(i =>
        {
            int left = ReclaimOrigin + i * ReclaimCellWidth;
            return new ManorListButton[]
            {
                new(new(left + 29, 712, 52, 53), "减少数量", _ => ChangeReclaim(i, -1)),
                new(new(left + 134, 712, 52, 53), "增加数量", _ => ChangeReclaim(i, 1))
            };
        }));
        reclaimList.ScrollTo(0);
        reclaimKeys = false;
        reclaimSource = source;
        buildingReclaimOpen = true;
        petHomeOpen = false;
        page = Page.BuildingInfo;
        PlayFarmSound(33);
    }

    private void CloseBuildingReclaim()
    {
        buildingReclaimOpen = false;
        reclaimBasket.Clear();
        page = Page.Manor;
    }

    private long ReclaimQuote => reclaimBasket.Sum(row => (long)FarmGame.ReclaimUnitPrice(row.Key) * row.Value);
    private int ReclaimOrigin => 10 + Math.Max(0, (Width - reclaimRows.Length * ReclaimCellWidth) / 2);

    private void ChangeReclaim(int index, int delta)
    {
        if (index < 0 || index >= reclaimRows.Length) return;
        var row = reclaimRows[index];
        int amount = Math.Clamp(reclaimBasket.GetValueOrDefault(row.Key) + delta, 0, row.Value);
        if (amount == 0) reclaimBasket.Remove(row.Key);
        else reclaimBasket[row.Key] = amount;
    }

    private void SelectAllReclaim()
    {
        bool all = reclaimRows.All(row => reclaimBasket.GetValueOrDefault(row.Key) == row.Value);
        reclaimBasket.Clear();
        if (!all) foreach (var row in reclaimRows) reclaimBasket.Add(row.Key, row.Value);
    }

    private void SubmitReclaim()
    {
        int amount = Game.SellStoredGoods(reclaimBasket);
        if (amount == 0) { PlayFarmSound(58); return; }
        reclaimAwardPosition = reclaimSource;
        reclaimAward = amount;
        reclaimAwardTime = animationTime;
        CloseBuildingReclaim();
        SaveProgress();
    }

    private void DrawReclaimProceeds(DrawingContext g)
    {
        if (reclaimAward == 0) return;
        double elapsed = animationTime - reclaimAwardTime;
        if (elapsed < 0 || elapsed >= 3) { reclaimAward = 0; return; }
        var point = reclaimAwardPosition - camera;
        var art = content.Picture("HudGold");
        int x = (int)point.X, y = (int)(point.Y - scene.TileHeight * elapsed - scene.TileHeight);
        byte alpha = (byte)Math.Clamp(255 * (1 - elapsed / 3),0,255);
        g.PushState();
        g.SetColorizeImages(true);
        g.SetColor(new Color(255,255,255,alpha));
        g.DrawImage(art, x - art.Width / 2, y - art.Height / 2);
        g.PopState();
        hud.Text(g,"+" + reclaimAward,x + art.Width / 2,y - hud.LineHeight(22) / 2,22,new Color(255,220,80,alpha));
    }

    private void DrawBuildingReclaim(DrawingContext g)
    {
        ManorHud.ShadeViewport(g, new(20, 20, 20, 200));
        g.SetColor(new Color(239,170,66)); g.FillRect(0,441,Width,327);
        g.DrawImage(content.Picture("BuildingHeader"),0,441,1280,81);
        g.DrawImage(content.Picture("BuildingOscar"),0,145);
        g.DrawImage(content.Picture("BuildingSelectAll"),400,467);
        g.DrawImage(content.Picture("BuildingCheckBox"),340,461);
        if (reclaimRows.Length > 0 && reclaimRows.All(row => reclaimBasket.GetValueOrDefault(row.Key) == row.Value))
            g.DrawImage(content.Picture("BuildingCheck"),340,467);
        g.DrawImage(content.Picture("BuildingSale"),480,454);
        g.DrawImage(content.Picture("IpadButtonClose"),950,447);
        var ink = new Color(102,0,0);
        hud.Text(g,BuildingLabel("JUNK_SHOP_TOTALPRICE"),640,495 - hud.LineHeight(30),30,ink);
        var coin = content.Picture("HudGold");
        g.DrawImage(coin,712,495-coin.Height);
        hud.Text(g,ReclaimQuote.ToString(),750,495 - hud.LineHeight(30),30,ink);
        reclaimList.Draw(g, DrawReclaimRows);
    }

    private void DrawReclaimRows(DrawingContext g)
    {
        var ink = new Color(102, 0, 0);
        float offset = reclaimList.Offset;
        for (int index = 0; index < reclaimRows.Length; index++)
        {
            int x = ReclaimOrigin + index * ReclaimCellWidth;
            if (x + ReclaimCellWidth <= offset || x >= Width + offset) continue;
            var row = reclaimRows[index];
            var item = ManorCatalog.Default.FindItem(row.Key)!;
            FieldArt(g,"Item",x + 105,Height - 153);
            FieldIcon(g,item.Id,x + 105,Height - 144,120);
            FieldLabel(g,item.Name,x+112,Height-210,ink);
            FieldLabel(g,"X"+row.Value,x+125,Height-84,ink,false);
            g.DrawImage(content.Picture("BuildingNumber"),x+74,Height-56);
            g.DrawImage(content.Picture("BuildingMinus"),x+29,Height-56);
            g.DrawImage(content.Picture("BuildingAdd"),x+134,Height-56);
            FieldLabel(g,reclaimBasket.GetValueOrDefault(row.Key).ToString(),x+110,Height-30,ink);
            if (reclaimKeys && reclaimFocus == index) DrawArcadeFocus(g,new(x+9,Height-227,195,221));
        }
    }

    private void KeyBuildingReclaim(KeyCode key)
    {
        if (key is KeyCode.Back or KeyCode.Escape) { CloseBuildingReclaim(); return; }
        if (key == KeyCode.Return) { SubmitReclaim(); return; }
        if (key == KeyCode.Space) { SelectAllReclaim(); return; }
        if (reclaimRows.Length == 0) return;
        if (key is KeyCode.Left or KeyCode.Right)
        {
            reclaimFocus = Math.Clamp(reclaimFocus + (key == KeyCode.Left ? -1 : 1),0,reclaimRows.Length-1);
            reclaimList.ScrollTo(reclaimFocus * ReclaimCellWidth - Width / 2 + ReclaimCellWidth / 2);
        }
        if (key is KeyCode.Up or KeyCode.Down) ChangeReclaim(reclaimFocus,key == KeyCode.Up ? 1 : -1);
        reclaimKeys = true;
    }
}
