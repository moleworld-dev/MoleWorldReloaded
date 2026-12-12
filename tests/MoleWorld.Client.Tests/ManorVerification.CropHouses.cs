using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal int CropFamily { get; init; } = FarmGame.FlowerHouseId;

    private FarmGame CropHouseFixture(FarmMap map, InitialEstateObject[] objects, int seed)
    {
        var farm = FarmGame.CreateEstate(map, CurrentTime, objects);
        SetFixtureBalance(farm, coins: 15_000, experience: 10_000_000, shells: 10);
        Require(farm.SelectPlant(seed), "select house seed in fixture");
        return farm;
    }

    private void ChooseHouseSeed(int seed)
    {
        Require(ChoosingSeed, "batch button opens the single-field list");
        int previous;
        do
        {
            previous = FocusedFieldSeedId;
            if (previous == seed) { Key(KeyCode.Return); return; }
            Key(KeyCode.Down);
        } while (FocusedFieldSeedId != previous);
        throw new InvalidOperationException($"Missing seed {seed} in the native picker.");
    }

    private IEnumerable<bool> VerifyCropHouses()
    {
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        int bed = FarmGame.CropHouseBed(CropFamily);
        int seed = CropFamily switch { FarmGame.FieldHouseId => FarmGame.PotatoId, FarmGame.FruitHouseId => 1101, _ => 3112 };
        CatalogItem plant = ManorCatalog.Default.FindItem(seed)!;
        string label = CropFamily switch { FarmGame.FieldHouseId => "fields", FarmGame.FruitHouseId => "fruit", _ => "flowers" };
        string header = CropFamily switch { FarmGame.FieldHouseId => "FieldCrops", FarmGame.FruitHouseId => "FieldFruit", _ => "FieldFlowers" };
        var objects = scene.InitialObjects.Select(o => o with
        { Id = o.Id == 6001 ? CropFamily : bed, Crop = 0, BuildingState = 4 }).ToArray();
        Tile house = objects.Single(o => o.Id == CropFamily).Site;
        var farm = CropHouseFixture(scene.Map, objects, seed);
        Storage!.UserData.Write("manor/home.bin", farm.Save());
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;

        Tap(ToScreen(house));
        yield return true;
        Require(InBuildingInfo && InformationBuildingSite == house, "touch opens original building detail");
        var detail = Capture("crop-house-" + label);
        MatchScreenArt(detail, "FieldPlantAll", 772, 553, 4);
        MatchScreenArt(detail, "FieldGatherAll", 772, 631, 4);
        Tap(new(854, 657));
        yield return true;
        Require(InManor, "gather dismisses the building and returns to the map");
        var empty = Capture("crop-house-" + label + "-empty");
        MatchScreenArt(empty, "TravelConfirm", 459, 438, 4);
        Tap(ToScreen(house));
        Require(InManor, "empty harvest notice blocks underlying buildings");
        Tap(new(516, 462));
        Tap(ToScreen(house));
        Tap(new(854, 579));
        yield return true;
        Require(ChoosingSeed, "plant goes directly to the original seed list");
        var picker = Capture("crop-house-" + label + "-seeds");
        var title = art.Picture(header);
        MatchScreenArt(picker, header, 841 - title.Width / 2, 41 - title.Height / 2, 5);
        int coins = Game.Coins, shells = Game.BonusCurrency;
        Require(Game.GetCropHouseStock(CropFamily, seed, CurrentTime).CanSow == 2, "two matching empty beds");
        ChooseHouseSeed(seed);
        if (plant.CostVipGold > 0)
        {
            yield return true;
            var quote = Capture("crop-house-seed-price");
            MatchScreenArt(quote, "TravelCancel", 551, 438, 4);
            Require(Game.BonusCurrency == shells && Game.GetCropHouseStock(CropFamily, seed, CurrentTime).Empty == 2,
                "opening the total shell quote spends nothing");
            Tap(new(610, 465));
            Require(ChoosingSeed && Game.BonusCurrency == shells, "cancel keeps the original premium seed list");
            Key(KeyCode.Return);
            Tap(new(447, 464));
            Tap(new(447, 464));
        }
        Require(InManor && Game.Coins == coins - 2 * plant.CostGold && Game.BonusCurrency == shells - 2 * plant.CostVipGold &&
            Game.GetCropHouseStock(CropFamily, seed, CurrentTime).Growing == 2, "one order plants two and charges exactly two units");
        Tap(ToScreen(house));
        Tap(new(854, 579));
        ChooseHouseSeed(seed);
        if (ChoosingSeed) Key(KeyCode.Escape);
        Require(Game.Coins == coins - 2 * plant.CostGold && Game.BonusCurrency == shells - 2 * plant.CostVipGold,
            "full beds cannot be charged again");
        var jobs = Game.FieldWorkers.Values.ToArray();
        Require(jobs.Length == 2 && jobs.All(job => job.PlantId == seed && job.Route.Count > 0),
            "both batch orders dispatch a resident before their growth timers start");
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(jobs.Max(job => job.EndsAt));
        yield return true;
        Tap(ToScreen(house));
        Require(InBuildingInfo, "reopen the room after the crop matures");
        var harvestActions = new List<FarmAction>();
        Game.ActionCompleted += (action, _) => harvestActions.Add(action);
        Tap(new(854, 657));
        Require(InManor && harvestActions.SequenceEqual([FarmAction.HarvestAll]) &&
            PlayingFarmSound(100) == (Audio != null) && !PlayingFarmSound(95), "batch harvest uses its own single sound");
        int quantity = CropFamily == FarmGame.FruitHouseId ? 6 : 2;
        int Inventory(FarmGame game) => game.InventoryCount(seed) + (seed == 3112 ? game.InventoryCount(3113) : 0);
        Require(Inventory(Game) == quantity, "matching plots pay out once at the original yield");
        Tap(ToScreen(house));
        Tap(new(854, 657));
        Tap(new(516, 462));
        Require(FarmGame.TryLoad(scene.Map, Storage!.UserData.Read("manor/home.bin")!, CurrentTime, out var restored) &&
            restored.BonusCurrency == shells - 2 * plant.CostVipGold && Inventory(restored) == quantity &&
            restored.HarvestAll(CropFamily, CurrentTime) == 0, "persisted shell balance, harvest and duplicate protection");
        Console.WriteLine($"D3D11 {CropFamily}: retail buttons and {header}, empty notice, two-bed sow/gather, " +
            $"one-time debit ({2 * plant.CostGold} coins, {2 * plant.CostVipGold} shells), {quantity} produce and save passed.");
    }
}
