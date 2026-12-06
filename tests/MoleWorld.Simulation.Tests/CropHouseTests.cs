using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class CropHouseTests
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 1, 3, 12, 0, 0, TimeSpan.Zero);
        Tile flowerHouse = new(10, 9), fruitHouse = new(26, 9);
        Tile[] flowers = [new(11, 9), new(3, 14), new(5, 14), new(7, 14)];
        Tile[] trees = [new(27, 9), new(5, 19)];
        Tile fieldHouse = new(19, 5);
        Tile[] fields = [new(20, 5), new(14, 17)];
        Tile newHouse = new(28, 20);
        var slots = flowers.Concat(trees).Concat(fields).Append(fieldHouse).Append(flowerHouse).Append(fruitHouse).Append(newHouse).ToArray();
        var map = new FarmMap(34, 25, new(17, 20), slots);
        var structures = flowers.Select(t => new InitialEstateObject(t, 2001, 0, 4, 0))
            .Concat(trees.Select(t => new InitialEstateObject(t, FarmGame.NurseryId, 0, 4, 0))).ToList();
        FarmGame Estate(int beans, int shells, int experience = 100_000_000)
        {
            byte[] data = FarmGame.CreateEstate(map, now, structures).Save();
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(17), beans);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(29), experience);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(33), shells);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(37), 339);
            uint hash = 2166136261;
            foreach (byte b in data.AsSpan(0, data.Length - 4)) hash = unchecked((hash ^ b) * 16777619);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(data.Length - 4), hash);
            Check(FarmGame.TryLoad(map, data, now, out var farm), "load estate");
            return farm;
        }
        var noHouse = Estate(1000, 10);
        const int flower = FarmGame.FlowerHouseId, fruit = FarmGame.FruitHouseId;
        Check(noHouse.PlantAll(flower, 3103, now) == 0 && noHouse.HarvestAll(fruit, now) == 0, "only purchased facilities operate");
        structures.Add(new(flowerHouse, flower, 0, 4, 0)); structures.Add(new(fruitHouse, fruit, 0, 4, 0));
        structures.Add(new(fieldHouse, FarmGame.FieldHouseId, 0, 4, 0));
        structures.AddRange(fields.Select(t => new InitialEstateObject(t, FarmGame.LandId, 0, 4, 0)));
        var bulk = Estate(130, 4);
        List<FarmAction> sounds = [];
        bulk.ActionCompleted += (action, _) => sounds.Add(action);
        var manual = Estate(130, 4);
        int xp = bulk.Experience;
        Check(bulk.GetCropHouseStock(flower, 3103, now) == new CropHouseStock(4, 0, 0, 0, 2), "preview respects funds");
        Check(bulk.PlantAll(fruit, 3103, now) == 0 && bulk.PlantAll(flower, 1101, now) == 0, "incompatible family rejected");
        Check(bulk.PlantAll(flower, 3103, now) == 2 && bulk.PlantAll(flower, 3103, now) == 0 &&
            bulk.Coins == 10 && bulk.HarvestAll(flower, now) == 0, "exact debit, repeated sow and early harvest");
        Tile[] chosen = flowers.Where(t => bulk.GetPlantId(t) == 3103).ToArray();
        Check(chosen.Length == 2 && chosen.Contains(flowers[0]), "one nearby and one distant bed");
        void Click(FarmGame farm, Tile site)
        {
            Check(farm.Click(site, now), "normal map input"); farm.Update(120, now);
        }
        Check(manual.SelectPlant(3103), "select regular flower");
        foreach (Tile t in chosen) Click(manual, t);
        now = now.AddHours(12);
        Check(bulk.HarvestAll(fruit, now) == 0 && bulk.HarvestAll(flower, now) == 2 && bulk.HarvestAll(flower, now) == 0,
            "harvest matching ripe family once");
        Check(sounds.SequenceEqual([FarmAction.Sow, FarmAction.HarvestAll]), "one successful action per batch, regardless of plot count");
        foreach (Tile t in chosen) Click(manual, t);
        Check(bulk.Coins == manual.Coins && bulk.Experience == manual.Experience && bulk.Experience - xp == 483 + 604 &&
            bulk.InventoryCount(3103) == manual.InventoryCount(3103) && bulk.InventoryCount(3103) == 2 &&
            bulk.QuestProgress == 2 && bulk.QuestProgress == manual.QuestProgress && bulk.Harvested == manual.Harvested,
            "same income, flower count, and quest credit as individual input");
        Check(bulk.PlantAll(flower, 3112, now) == 2 && bulk.BonusCurrency == 0, "pay exactly two premium seeds");
        var quoted = Estate(1000, 50);
        Check(quoted.PlantAll(flower, 3112, now, maxCount: 0) == 0 && quoted.BonusCurrency == 50,
            "cancelled or empty order changes no beds or currency");
        List<Tile> planted = [];
        Check(quoted.PlantAll(flower, 3112, now, maxCount: 1, onSown: planted.Add) == 1 && planted.Count == 1 &&
            quoted.BonusCurrency == 48 && quoted.GetPlantId(planted[0]) == 3112, "increased capacity cannot exceed the confirmed quote");
        var workers = Estate(5000, 50);
        Check(workers.PlantAll(flower, 3103, now) == 3 && workers.AvailableResidentCount == 0 &&
            workers.PlantAll(fruit, 1101, now) == 0, "shared resident limit across both facilities");
        now = now.AddDays(10);
        Check(workers.GetCropHouseStock(flower, 3103, now).Mature == 3 && workers.HarvestAll(flower, now) == 3,
            "membership tier four and above keeps the flowers harvestable");
        var orchard = Estate(1200, 0);
        xp = orchard.Experience;
        Check(orchard.PlantAll(fruit, 1101, now) == 2 && orchard.Coins == 200, "both nursery seed prices paid");
        now = now.AddHours(12);
        Check(orchard.HarvestAll(fruit, now) == 2 && orchard.Coins == 200 + 649 + 519 &&
            orchard.Experience == xp + 737 + 590 && orchard.InventoryCount(1101) == 6,
            "nearby nursery reward is 125 percent, fruit count is always three");
        Check(FarmGame.TryLoad(map, orchard.Save(), now, out var restored) && restored.HarvestAll(fruit, now) == 0 &&
            restored.InventoryCount(1101) == 6, "no second payout after reload");
        const int ranch = FarmGame.FieldHouseId, potato = FarmGame.PotatoId;
        var regular = Estate(2, 0);
        xp = regular.Experience;
        Check(regular.PlantAll(ranch, 3103, now) == 0 && regular.PlantAll(ranch, 1101, now) == 0 &&
            regular.PlantAll(flower, potato, now) == 0 && regular.PlantAll(ranch, potato, now) == 2 && regular.Coins == 0,
            "regular crop house operates only on two matching ordinary beds");
        now = now.AddMinutes(5);
        Check(regular.HarvestAll(flower, now) == 0 && regular.HarvestAll(ranch, now) == 2 &&
            regular.InventoryCount(potato) == 2 && regular.Experience == xp + 11 + 9 && regular.Coins == 5 + 4 &&
            regular.HarvestAll(ranch, now) == 0, "nearby plain yields, actual potatoes and no double claim");
        var poor = Estate(0, 0);
        Check(poor.PlantAll(ranch, potato, now) == 0 && poor.PlantAll(ranch, FarmGame.SpinachId, now) == 2 &&
            poor.Coins == 0, "free spinach still grows on empty-wallet regular beds");
        var cardFields = Estate(30, 6);
        xp = cardFields.Experience;
        Check(cardFields.BuyBoostCard(20201, now) && cardFields.BuyBoostCard(20203, now) &&
            cardFields.PlantAll(ranch, FarmGame.SpinachId, now) == 2, "start both 120 percent cards and sow spinach");
        now = now.AddSeconds(10);
        Check(cardFields.HarvestAll(ranch, now) == 2 && cardFields.Experience == xp + 4 &&
            cardFields.Coins == 34 && cardFields.InventoryCount(FarmGame.SpinachId) == 2,
            "a base of one rounds up to two on each bed independently for coins and experience");
        Check(cardFields.SelectConstruction(5001) && cardFields.PlaceConstruction(newHouse, now), "order the red house");
        now = now.AddMilliseconds(100);
        cardFields.Update(0, now);
        now = now.AddSeconds(120);
        cardFields.Update(0, now);
        Check(cardFields.GetLand(newHouse) == LandStage.Ready && cardFields.Experience == xp + 4 + 21 &&
            cardFields.Coins == 4, "finishing the red house awards boosted XP and charges its normal price only");
        var cardFlowers = Estate(120, 6);
        xp = cardFlowers.Experience;
        Check(cardFlowers.PlantAll(flower, 3103, now) == 2, "sow two tulips before purchasing cards");
        now = now.AddHours(12);
        Check(cardFlowers.BuyBoostCard(20201, now) && cardFlowers.BuyBoostCard(20203, now) &&
            cardFlowers.HarvestAll(flower, now) == 2 && cardFlowers.Experience == xp + 725 + 580 &&
            cardFlowers.Coins == 0 && cardFlowers.InventoryCount(3103) == 2, "tulips boost XP after range; each yields one flower");
        var cardTrees = Estate(1000, 6);
        xp = cardTrees.Experience;
        Check(cardTrees.PlantAll(fruit, 1101, now) == 2, "sow two banana trees before purchasing cards");
        now = now.AddHours(12);
        Check(cardTrees.BuyBoostCard(20201, now) && cardTrees.BuyBoostCard(20203, now) &&
            cardTrees.HarvestAll(fruit, now) == 2 && cardTrees.Experience == xp + 884 + 707 &&
            cardTrees.Coins == 778 + 623 && cardTrees.InventoryCount(1101) == 6 &&
            cardTrees.HarvestAll(fruit, now) == 0, "fruit boosts rewards after range; each tree yields three bananas once");
        const int beforeLevel25 = 1_194_249;
        var tierFruit = Estate(500, 0, beforeLevel25);
        Check(tierFruit.Level == 24 && tierFruit.SowField(trees[1], 1101, now), "sow a banana before the membership threshold");
        now = now.AddHours(12);
        Check(tierFruit.FinishField(trees[1], now) && tierFruit.Level == 25 && tierFruit.Experience == beforeLevel25 + 560 &&
            tierFruit.Coins == 506 && tierFruit.InventoryCount(1101) == 3, "fruit XP uses 1.12 then its gold uses the new 1.15 rate");
        var tierField = Estate(12, 0, beforeLevel25);
        Check(tierField.SowField(fields[1], 3012, now), "sow a cucumber before the membership threshold");
        now = now.AddMinutes(30);
        Check(tierField.FinishField(fields[1], now) && tierField.Level == 25 && tierField.Experience == beforeLevel25 + 56 &&
            tierField.Coins == 39, "ordinary field pays gold before XP, both at the previous tier");
        now = new DateTimeOffset(new DateTime(2026, 2, 1, 20, 0, 0, DateTimeKind.Local));
        var moonflowers = Estate(0, 5);
        moonflowers.NightEffectsEnabled = true;
        xp = moonflowers.Experience;
        Check(moonflowers.SowField(flowers[0], 3112, now), "sow one moonflower in range");
        now = now.AddDays(1);
        Check(moonflowers.BuyBoostCard(20201, now) && moonflowers.FinishField(flowers[0], now) &&
            moonflowers.InventoryCount(3112) == 0 && moonflowers.InventoryCount(3113) == 1 && moonflowers.Coins == 0 &&
            moonflowers.Experience == xp + 3893, "moonflower doubles night XP and applies range, card and float32 membership in order");
        Console.WriteLine("Crop houses: family, funds, workers, range, individual rewards, repeated actions and reload passed.");
    }

    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Crop houses: " + detail);
    }
}
