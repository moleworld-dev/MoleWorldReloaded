namespace MoleWorld.Simulation;

public readonly record struct InitialEstateObject(Tile Site, int Id, int Crop, int BuildingState, int AgeSeconds);

public sealed partial class FarmGame
{
    public static FarmGame CreateEstate(FarmMap map, DateTimeOffset now, IEnumerable<InitialEstateObject> objects, bool startTutorial = false)
    {
        var game = new FarmGame(map, now) { explicitQuestAcceptance = startTutorial, AwaitingQuestAcceptance = startTutorial };
        foreach (var item in objects)
        {
            if (!map.IsPlot(item.Site) || game.GetStructureId(item.Site) != 0)
                throw new InvalidDataException("The original estate has an invalid starting site.");
            if (IsSeedBed(item.Id) && item.BuildingState == 1)
            {
                if (item.Crop != 0) throw new InvalidDataException("An unplowed field cannot contain a crop.");
                game.building.Add(item.Site, new(game.lastTime, false));
            }
            else if (IsCrossing(item.Id) && item.BuildingState is >= 1 and <= 3)
            {
                var phase = item.BuildingState == 3 ? CrossingAppearance.RestoredLastPhase : CrossingAppearance.Worksite;
                game.building.Add(item.Site, new(game.lastTime - item.AgeSeconds * 1000L, false) { Crossing = new(phase, 0) });
            }
            else if (UsesBuildingWorker(item.Id) && item.BuildingState is >= 1 and <= 3)
                game.building.Add(item.Site, new(game.lastTime - item.AgeSeconds * 1000L, false));
            else
            {
                game.land.Add(item.Site);
                if (IsTimedProducer(Item(item.Id))) game.ranchCollection[item.Site] = game.lastTime;
            }
            if (item.Id != LandId) game.structureKinds.Add(item.Site, item.Id);
            if (item.BuildingState > 4) game.upgrades.Add(item.Site, item.BuildingState - 4);
            if (item.Id == 5001 && item.BuildingState >= 4) game.initialHousedResidents = 1 + game.GetUpgradeLevel(item.Site);
            if (item.Id == PrincessVillaId) game.princessCooldown = game.lastTime;
            if (item.Crop != 0)
                game.crops.Add(item.Site, new Crop(item.Crop, CropStage.Planted, game.lastTime - item.AgeSeconds * 1000L));
            game.Occupy(item.Site, item.Id);
        }
        game.AddInitialDecorations(now.ToUnixTimeMilliseconds());
        game.RestorePlows();
        game.RestoreResidences();
        game.RestoreCrossings();
        game.InitializeFieldWorkers(game.lastTime);
        game.RestoreFieldAttendants();
        if (!game.RestoreWaterTower(fromDefaultEstate: true)) throw new InvalidDataException("The estate contains duplicate water towers.");
        if (game.land.Count > 0) game.Status = "菠菜成熟了！点选土地收获，或到商店添一块新地";
        return game;
    }
}
