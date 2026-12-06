using MoleWorld.Client.Residents;
using MoleWorld.Simulation;

namespace MoleWorld.Client;

public partial class ManorApp
{
    // Commit the complete accepted order before saving. The old crop stays visible on
    // each subsequent bed until its original 1/24-second display interval expires.
    private readonly Dictionary<Tile, (double Until, int PreviousPlant)> batchBeds = [];
    private FarmGame? batchEstate;
    private bool confirmedSowSoundPlayed;

    private int? PreviousBatchPlant(Tile tile)
    {
        if (batchEstate != Game || !batchBeds.TryGetValue(tile, out var change)) return null;
        if (animationTime < change.Until) return change.PreviousPlant;
        batchBeds.Remove(tile);
        return null;
    }

    private void SowFromHouse(int seed, int maximum, bool confirmed)
    {
        int house = seedHouse;
        seedHouse = 0;
        page = Page.Manor;
        batchBeds.Clear();
        batchEstate = Game;
        int index = 0;
        confirmedSowSoundPlayed = confirmed;
        try
        {
            crowd.BeginBatchFieldWorkers(Game);
            if (Game.PlantAll(house, seed, CurrentTime, maximum, tile =>
                {
                    crowd.BindFieldWorker(Game, tile);
                    double shown = animationTime + ++index / 24.0;
                    batchBeds[tile] = (shown, 0);
                    ShowPurchaseCost(tile, seed, shown);
                }, workerFor: tile => crowd.SelectBatchFieldWorker(Game, tile)) > 0) SaveProgress();
        }
        finally { confirmedSowSoundPlayed = false; }
    }

    private void GatherFromHouse(int house)
    {
        PlayFarmSound(37);
        page = Page.Manor;
        batchBeds.Clear();
        batchEstate = Game;
        int index = 0;
        int count = Game.HarvestAll(house, CurrentTime, tile =>
        {
            int plant = Game.GetPlantId(tile);
            if (ManorCatalog.Default.FindItem(plant)?.Type == 26) plant = Game.GetFlowerFrame(tile, CurrentTime).Id;
            batchBeds[tile] = (animationTime + ++index / 24.0, plant);
        });
        if (count > 0) SaveProgress();
        else manorNotice = ResidentMessageBox.Notice(FieldString("NO_MATURE_CROPS_MESSAGE"));
    }
}
