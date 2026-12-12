using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyRanch()
    {
        Require(Game.BeginFishing() && Game.CompleteFishing(1, 400000) && Game.BeginCutFruit() &&
            Game.CompleteCutFruit(1, 0, 5000), "fund the isolated ranch profile");

        void OpenShelf() { Key((KeyCode)'B'); }
        void Choose(int id)
        {
            SelectStoreItem(id);
            Tap(new(266, 683));
            Require(InManor && Game.SelectedConstructionId == id, "selected animal or ranch through shop");
        }

        Tile Find(bool animal, Tile ranch = default)
        {
            var cells = from x in Enumerable.Range(0, Game.Map.Width) from y in Enumerable.Range(0, Game.Map.Height)
                        let cell = new Tile(x, y)
                        where InMapView(ToScreen(cell)) && !Game.IsWalkBlocked(cell) &&
                            (!animal || Game.GetRanchArea(ranch).Contains(cell))
                        orderby System.Numerics.Vector2.DistanceSquared(ToScreen(cell), new(512, 450))
                        select cell;
            var bytes = Game.Save();
            foreach (var cell in cells)
            {
                Require(FarmGame.TryLoad(Game.Map, bytes, CurrentTime, out var preview), "preview purchase site");
                if (!preview.PlaceConstruction(cell, CurrentTime)) continue;
                preview.Update(120, CurrentTime);
                if (preview.GetStructureId(cell) == Game.SelectedConstructionId) return cell;
            }
            throw new InvalidOperationException("No visible valid site for the ranch test.");
        }

        OpenShelf(); Choose(FarmGame.EngineeringRoomId);
        var engineering = FindVisibleBuildSite();
        PlaceOnMap(engineering);
        FinishBoughtWorksite(engineering);
        yield return true;
        OpenShelf();
        yield return true;
        Capture("ranch-shop");
        Choose(FarmGame.RanchId);
        var farm = Find(false);
        int startingCoins = Game.Coins;
        PlaceOnMap(farm);
        Require(Game.GetLand(farm) == LandStage.Building &&
            Game.Coins == startingCoins - ManorCatalog.Default.FindItem(FarmGame.RanchId)!.CostGold,"ranch purchased at the catalogued price");
        FinishBoughtWorksite(farm);
        yield return true;
        OpenShelf(); Choose(10001);
        var chicken = Find(true, farm);
        PlaceOnMap(chicken);
        Require(Game.GetProduction(farm, CurrentTime) is { Experience: 115, Animals.Count: 1 }, "placed hen contributes to ranch");
        Key((KeyCode)'E'); Tap(ToScreen(chicken));
        var saved = Game.Save();
        var next = Game.GetRanchArea(farm).First(cell =>
        {
            if (!InMapView(ToScreen(cell)) || cell == chicken || Game.IsWalkBlocked(cell)) return false;
            return FarmGame.TryLoad(Game.Map, saved, CurrentTime, out var copy) && copy.MoveLivestock(chicken, cell, CurrentTime);
        });
        DragBuilding(chicken,next); TapEditTool(0);
        Require(Game.GetStructureId(next) == 10001 && Game.GetStructureId(chicken) == 0 &&
            Game.GetProduction(farm, CurrentTime) is { Animals.Count: 1 }, "pointer relocation preserves the existing animal and its yield");
        Tap(ToScreen(farm));
        yield return true;
        Capture("ranch-inspector");
        Key((KeyCode)'U');
        Require(Game.GetProduction(farm, CurrentTime) is { IntervalSeconds: 43200 }, "upgrade through inspector");
        Key(KeyCode.Escape);
        testTime = testTime.AddHours(12);
        yield return true;
        int xp = Game.Experience;
        var prompt = ProductionFlagAt(farm);
        Tap(new(prompt.X + prompt.Width / 2, prompt.Y + prompt.Height / 2));
        Require(Game.Experience == xp + 115 && !Game.IsProductionReady(farm, CurrentTime), "pointer harvest settled hen and ranch once");
        Require(PlayingFarmSound(FarmGame.RanchId) && !PlayingFarmSound(99), "ranch harvest plays SOUND_040");
        Console.WriteLine("D3D11 ranch shelf, placement, animal influence, inspector, upgrade and collection passed.");
        foreach (bool frame in VerifyEditing()) yield return frame;
        foreach (bool frame in VerifySouthExpansion()) yield return frame;
    }
}
