using MoleWorld.Simulation;

internal static class HousingTests
{
    internal static void Run(DateTimeOffset now)
    {
        Tile house = new(12, 10), engineer = new(35, 12), store = new(52, 12);
        var map = new FarmMap(65, 28, new(4, 12), [house, engineer, store]);
        var game = FarmGame.CreateEstate(map, now, [new(house, 5001, 0, 4, 0), new(engineer, 13001, 0, 4, 0), new(store, 16059, 0, 4, 0)]);
        void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException(message);
        }
        int xp = game.Experience, coins = game.Coins;
        Check(game.GetBuildingUpgradeOffer(house) == new BuildingUpgradeOffer(0, 500, false, BuildingUpgradeLock.Coins) &&
            !game.UpgradeStructure(house, now) && game.Coins == coins, "insufficient beans cannot upgrade");
        var options = game.HouseRemodelOptions(house);
        Check(options.Count == 23 && !options.Any(i => i.Id is 5001 or 5009 or 60004) &&
            options.SequenceEqual(options.OrderBy(i => i.Level).ThenBy(i => i.Id)), "original remodel choices and ordering");
        Check(game.GetHouseRemodelOffer(house, 5008).Lock == HouseRemodelLock.Level &&
            game.GetHouseRemodelOffer(house, 5016) is { Price: 6, UsesShells: true, RequiredLevel: 0, Lock: HouseRemodelLock.Shells } &&
            !game.RemodelHouse(house, 5016, now) && game.Experience == xp, "level gate only applies to ordinary designs");
        Check(game.BeginFishing() && game.CompleteFishing(1, 400000) && game.BeginCutFruit() &&
            game.CompleteCutFruit(1, 0, 5000), "earn construction money and unlock normal designs");
        Check(!game.CanSelectConstruction(5010) && !game.HouseRemodelOptions(house).Any(i => i.Id == 60004),
            "exclusive model is obtained through remodelling only");
        Check(game.BuyBoostCard(20201, now) && game.BuyBoostCard(20203, now), "active earnings cards during upgrades");
        int residents = game.ResidentCount, idle = game.AvailableResidentCount;
        int births = 0;
        game.HouseResidentAdded += (_, count) => births += count;
        xp = game.Experience;
        coins = game.Coins;
        Check(game.UpgradeStructure(house, now) && game.FlipStructure(house, now) && births == 1 &&
            game.Coins == coins - 500 && game.Experience == xp && game.ResidentCount == residents + 1 &&
            game.AvailableResidentCount == idle + 1, "first upgrade has a fixed price, no XP and one immediate resident");

        game = TutorialQuestTests.LoadQuest(now, game.Save(), 24, xp, phase: 2, map: map);
        Check(game.AcceptQuest(now) && !game.CanClaimQuest && game.GetUpgradeLevel(house) == 1,
            "accepting #24 does not count the already upgraded house");
        game.HouseResidentAdded += (site, count) =>
        {
            Check(site == house && game.GetUpgradeLevel(site) == 2 && game.CanClaimQuest,
                "house birth follows the committed grade and quest progress");
            births += count;
        };
        int shells = game.BonusCurrency;
        Check(game.UpgradeStructure(house, now) && game.CanClaimQuest && !game.UpgradeStructure(house, now) &&
            game.BonusCurrency == shells - 4 && game.Experience == xp && game.ResidentCount == residents + 2 &&
            game.AvailableResidentCount == idle + 2 && births == 2, "one new upgrade finishes #24, with no duplicate charge at the cap");
        Check(game.ClaimQuest() && game.Experience == xp + 240 && game.ActiveQuestId == 25 && !game.ClaimQuest(),
            "#24 pays its raw quest XP only when confirmed");

        residents = game.ResidentCount;
        shells = game.BonusCurrency;
        xp = game.Experience;
        Check(game.RemodelHouse(house, 5010, now) && !game.RemodelHouse(house, 5010, now) &&
            game.BonusCurrency == shells - 4 && game.Experience == xp + 240 && game.GetUpgradeLevel(house) == 2 &&
            game.IsFlipped(house) && game.ResidentCount == residents, "a remodel preserves occupants and placement, charging once");
        Check(game.GetHouseRemodelOffer(house, 5002) is { Price: 500, LeavesPremiumDesign: true, UsesShells: false },
            "returning from a premium design requests confirmation");
        Check(game.StoreStructure(house, now) && FarmGame.TryLoad(map, game.Save(), now, out var _),
            "a remodel-exclusive house can be kept in original house storage and loaded");
        Check(game.PlaceStored(5010, 2, house, true, now) && game.GetStructureId(house) == 5010 &&
            game.IsFlipped(house) && game.ResidentCount == residents && births == 2 && game.QuestProgress == 0,
            "remodel and warehouse redeployment preserve housing grade without another birth or quest event");
        Console.WriteLine("PASS house upgrade costs and resident births, #24 new action and reward, remodel card XP, warehouse grade and population.");
    }
}
