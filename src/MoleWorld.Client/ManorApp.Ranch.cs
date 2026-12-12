using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private FarmGame? areaGame;
    private long areaLayout = -1;
    private int areaGrade = -1;
    private Tile? areaSite;
    private (Tile Site, int Dx, int Dy)[] areaEdges = [];

    private void CollectFacilityOutput(Tile site)
    {
        if (FarmGame.UsesResidentFlag(Game.GetStructureId(site)))
        {
            var beds = VisibleSites();
            int index = Array.FindIndex(beds, bed => bed.Tile == site);
            if (index < 0 || !crowd.CallResidentToDecoration(scene, Game, beds[index], CurrentTime)) return;
        }
        else if (!Game.TryCollectProduction(site, CurrentTime)) return;
        selected = null;
        SaveProgress();
    }

    private bool TryUseMine(Tile site)
    {
        if (Game.GetStructureId(site) != FarmGame.MineId || Game.GetLand(site) != LandStage.Ready) return false;
        if (Game.IsProductionReady(site, CurrentTime)) CollectFacilityOutput(site);
        else OpenArcadeRoom(site);
        return true;
    }

    private void DrawRanchBoundary(DrawingContext g)
    {
        if (!editing) return;
        Tile? facility = null;
        if (placing && PlacementItem() is {} item)
        {
            int id = FarmGame.FacilityForContributor(item.Type);
            if (id != 0) facility = VisibleSites().Where(s => Game.GetStructureId(s.Tile) == id)
                .Select(s => (Tile?)s.Tile).FirstOrDefault();
        }
        else if (selected is {} inspected && Game.GetStructureId(inspected) is FarmGame.RanchId or FarmGame.LumberMillId or FarmGame.MineId)
            facility = inspected;
        if (facility is not {} site) return;
        int grade = Game.GetUpgradeLevel(site);
        if (areaGame != Game || areaLayout != Game.LayoutRevision || areaGrade != grade || areaSite != site)
        {
            var tiles = Game.GetProductionArea(site).ToHashSet();
            areaEdges = (from cell in tiles from dx in new[] { -1, 1 } from dy in new[] { -1, 1 }
                         where !tiles.Contains(FarmMap.Neighbor(cell, dx, dy)) select (cell, dx, dy)).ToArray();
            areaGame = Game;
            areaLayout = Game.LayoutRevision;
            areaGrade = grade;
            areaSite = site;
        }
        g.SetColor(new Color(255, 235, 118));
        foreach (var (cell, dx, dy) in areaEdges)
        {
            Vector2 p = ToScreen(cell);
            g.DrawLine((int)p.X + dx * scene.TileWidth / 2, (int)p.Y, (int)p.X, (int)p.Y + dy * scene.TileHeight / 2);
        }
    }

    private void DrawRanchInspector(DrawingContext g)
    {
        if (selected is not {} tile || placing || !editing || Game.GetLand(tile) != LandStage.Ready) return;
        var item = ManorCatalog.Default.FindItem(Game.GetStructureId(tile));
        if (item == null) return;
        var output = Game.GetProduction(tile, CurrentTime);
        int facilityId = FarmGame.FacilityForContributor(item.Type);
        if (facilityId != 0)
        {
            string building = ManorCatalog.Default.FindItem(facilityId)!.Name;
            ManorHud.Panel(g, new(17, 127, 443, 92), ManorHud.Brown, ManorHud.Cream);
            hud.Text(g, content.Format($"{item.Name}  ·  {building}经验 +{item.Field("update_out_exp")}"), 30, 140, 20, ManorHud.Ink);
            hud.Text(g, content.Format($"放在{building}范围内，采收时一同结算。"), 30, 167, 16, ManorHud.Ink);
            return;
        }
        if (output == null) return;
        ManorHud.Panel(g, new(17, 127, 488, 92), ManorHud.Brown, ManorHud.Cream);
        string detail = item.Id switch {
            FarmGame.RanchId => content.Format($"牲畜 {output.Contributors.Count} 只"),
            FarmGame.LumberMillId => content.Format($"木料 {output.Contributors.Count} 件"),
            FarmGame.MineId => content.Format($"矿石 {output.Contributors.Count} 件"),
            _ => item.Name
        };
        string rewards = output.Experience > 0 ? content.Format($"{output.Experience} 经验") : "";
        if (output.Coins > 0) rewards += (rewards.Length == 0 ? "" : "  ·  ") + content.Format($"{output.Coins} 摩尔豆");
        hud.Text(g, $"{detail}  ·  {rewards}", 30, 140, 19, ManorHud.Ink);
        var remaining = TimeSpan.FromSeconds(output.RemainingSeconds);
        string wait = remaining.Days > 0 ? content.Format($"{remaining.Days} 天 {remaining.Hours} 小时") :
            remaining.Hours > 0 ? content.Format($"{remaining.Hours} 小时 {remaining.Minutes} 分") :
            remaining.Minutes > 0 ? content.Format($"{remaining.Minutes} 分 {remaining.Seconds} 秒") : content.Format($"{remaining.Seconds} 秒");
        string cooldown = output.RemainingSeconds == 0 ? "可领取，结束布置后点击采收" : content.Format($"距下次采收 {wait}");
        hud.Text(g, cooldown, 30, 170, 16, ManorHud.Ink);
    }
}
