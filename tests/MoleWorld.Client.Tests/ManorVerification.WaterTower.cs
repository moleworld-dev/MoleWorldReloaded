using WindEngine.Input;
using System.Globalization;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? WaterTowerSession { get; init; }

    private void FundWaterTower()
    {
        PrepareResidentCampaign();
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var farm = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
        Require(farm.BeginFishing() && farm.CompleteFishing(1, 400000) &&
            farm.BeginCutFruit() && farm.CompleteCutFruit(1, 0, 6000), "funded the fixture through game rewards");
        farm.UpdateAchievements(0);
        Storage.UserData.Write("manor/home.bin", farm.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
    }

    // Pick an ordinary purchase instant near today that exercises the single-furniture prize branch.
    private static DateTimeOffset FurniturePurchaseTime()
    {
        var candidate = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).AddMinutes(-70);
        if (candidate.Hour == 23) candidate = new DateTimeOffset(candidate.Year, candidate.Month, candidate.Day,
            22, 55, 0, candidate.Offset);
        long start = candidate.ToUnixTimeMilliseconds();
        for (long t = start; t < start + 4096; t++)
        {
            int roll = new Random(unchecked((int)(t ^ (t >> 32) ^ 0x9E3779B9L))).Next(100);
            if (roll is >= 30 and < 50) return DateTimeOffset.FromUnixTimeMilliseconds(t);
        }
        throw new InvalidOperationException("No archway reward in the tested purchase window");
    }

    private Tile TowerPlacementPoint(int id)
    {
        var candidates = from x in Enumerable.Range(1, Game.Map.Width - 2)
                         from y in Enumerable.Range(1, Game.Map.Height - 2)
                         let tile = new Tile(x, y)
                         let point = ToScreen(tile)
                         where point.X is > 355 and < 715 && point.Y is > 320 and < 540 &&
                             Game.CanPreviewPlacement(null, tile, id, false, false)
                         orderby Vector2.DistanceSquared(point, new(540, 445))
                         select tile;
        return candidates.First();
    }

    private void TowerRecommendations()
    {
        Tap(new(946, 711));
        Tap(new(512, 376));
        Require(ManorStore.Merchandise(Game, 3)[0].Id == FarmGame.WaterTowerId &&
            ManorStore.Merchandise(Game, 9).Count(i => i.Id == FarmGame.WaterTowerId) == 1,
            "the first recommendation and the amusement shelf both list the original tower");
    }

    private void TowerReturnHome()
    {
        for (int i = 0; i < 6 && !InManor; i++) Key(KeyCode.Escape);
        Require(InManor, "returned from the friend estate to the home map");
    }

    private IEnumerable<bool> VisitTowerFriend(bool lele)
    {
        string friend = lele ? "lele" : "silt";
        Tap(new(81, 710));
        Tap(lele ? new(201, 515) : new(585, 512));
        Tap(new(341, 148));
        if (lele) Tap(new(540, 673));
        yield return true;
        Require(GuestWaterTowerPoint.HasValue, $"original water-drop flag is visible at {friend}'s tower");
        Vector2 flag = GuestWaterTowerPoint!.Value;
        Capture("water-tower-" + friend + "-flag");
        int xp = Game.Experience, water = Game.GetWaterTower(CurrentTime).Water;
        Tap(flag);
        Require(IsWateringGuestTower && Game.Experience == xp, "a click starts the original watering animation before payment");
        base.OnUpdate(TimeSpan.FromSeconds(.25));
        yield return true;
        Capture("water-tower-" + friend + "-watering");
        for (int i = 0; i < 100 && IsWateringGuestTower; i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
        Require(!IsWateringGuestTower && !Game.CanWaterNpcTower(friend, CurrentTime) && GuestWaterTowerPoint == null &&
            Game.Experience == xp + 2000 && Game.GetWaterTower(CurrentTime).Water == water + 5,
            $"{friend}: visitor XP {xp} to {Game.Experience}, tower water {water} to {Game.GetWaterTower(CurrentTime).Water}");
        Tap(flag);
        Require(!IsWateringGuestTower && Game.Experience == xp + 2000, "repeat visit cannot start a second gift");
        TowerReturnHome();
    }

    private void ReadyTowerPreview()
    {
        for (int i = 0; i < 100 && !WaterTowerRewardOpen; i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
        Require(WaterTowerRewardOpen, "the tower animation opened the real reward sheet");
    }

    private IEnumerable<bool> VerifyWaterTower(string mode)
    {
        string record = Path.Combine(runRoot, "water-tower-checkpoint.txt");
        bool first = mode == "water-tower";
        if (first)
        {
            testTime = FurniturePurchaseTime();
            FundWaterTower();
        }
        else testTime = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(File.ReadAllLines(record)[0], CultureInfo.InvariantCulture));
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;

        if (first)
        {
            const int constructionExperience = 560; // 500 catalog XP with the tier-four 12% membership bonus.
            int balance = Game.Coins, xp = Game.Experience;
            Require(Game.VipTier == 4 && Game.GetActiveBoostCard(true, CurrentTime) == 0,
                "the funded fixture uses the tier-four construction yield without an experience card");
            TowerRecommendations();
            yield return true;
            Capture("water-tower-recommendation");
            Tap(new(266, 683));
            Require(EditingObject && Game.SelectedConstructionId == FarmGame.WaterTowerId && Game.Coins == balance,
                "choosing the tower opens its uncharged map preview");
            TapEditTool(2);
            Require(!EditingObject && Game.OwnedCount(FarmGame.WaterTowerId) == 0 && Game.Coins == balance,
                "cancelled purchase has no cost or building");
            TowerRecommendations();
            Tap(new(266, 683));
            Tile site = TowerPlacementPoint(FarmGame.WaterTowerId);
            PlaceOnMap(site);
            for (int i = 0; i < 120 && Game.GetLand(site) != LandStage.Ready; i++)
                base.OnUpdate(TimeSpan.FromSeconds(.2));
            Require(Game.GetStructureId(site) == FarmGame.WaterTowerId && Game.GetLand(site) == LandStage.Ready &&
                Game.Coins == balance - 2000 && Game.Experience == xp + constructionExperience,
                $"placed tower at {site} once: balances {Game.Coins}/{balance}, XP {Game.Experience}/{xp}, status {Game.Status}");
            yield return true;
            Capture("water-tower-built");
            Console.WriteLine($"Placed tower {site} at {testTime:O}, 2000 beans, {constructionExperience} experience.");
            var initial = Game.GetWaterTower(CurrentTime);
            Require(initial.Site == site && initial.Water == 0 && initial.RemainingSeconds == 432000 && !initial.Ready,
                "a real tower starts its five-day window with zero water");
            Tap(ToScreen(site));
            Require(InWaterTower, "tapping the physical tower opens its status");
            yield return true;
            MatchScreenArt(Capture("water-tower-empty"), "WaterTower_progressbarback", 738, 531, 3);
            Tap(new(980, 45));
            foreach (bool frame in VisitTowerFriend(true)) yield return frame;
            Tap(ToScreen(site));
            Require(InWaterTower && Game.GetWaterTower(CurrentTime).Water == 5, "the real status panel now reports half a tank");
            yield return true;
            Capture("water-tower-half");
            Tap(new(980,45));
            foreach (bool frame in VisitTowerFriend(false)) yield return frame;

            Tap(new(81,710)); Tap(new(585,512)); Tap(new(182,466));
            yield return true;
            Require(GuestWaterTowerPoint == null && !Game.CanWaterNpcTower("silt", CurrentTime) &&
                Game.GetWaterTower(CurrentTime).Water == 10, "the winter view shares the summer Silt visit limit");
            TowerReturnHome();
            Tap(ToScreen(site));
            var full = Game.GetWaterTower(CurrentTime);
            Require(InWaterTower && full.CountingDown && full.HarvestSeconds == 3600 && !full.Ready,
                "the second visitor starts a real one-hour countdown");
            yield return true;
            MatchScreenArt(Capture("water-tower-full-hour"), "WaterTower_progressbar", 738, 531, 3);
            testTime = testTime.AddSeconds(3599);
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
            yield return true;
            Require(!Game.GetWaterTower(CurrentTime).Ready && Game.GetWaterTower(CurrentTime).HarvestSeconds == 1,
                "ten units of water do not pay out a second early");
            Capture("water-tower-last-second");
            testTime = testTime.AddSeconds(1);
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
            yield return true;
            Require(Game.GetWaterTower(CurrentTime).Ready, "the collect button becomes usable on the hour");
            MatchScreenArt(Capture("water-tower-collect"), "WaterTower_bulletin_get_reward", 780, 678, 3);
            Tap(new(847,699));
            ReadyTowerPreview();
            yield return true;
            int[] prizeFrame = Capture("water-tower-prize");
            MatchScreenArt(prizeFrame, "WaterTower_watertower_title", 399, 210, 3);
            MatchScreenArt(prizeFrame, "WaterTower_watertower_subtitle", 373, 289, 3);
            MatchScreenArt(prizeFrame, "WaterTower_14968", 476, 344, 3);
            MatchScreenArt(prizeFrame, "WaterTower_buttonconfirm1", 451, 460, 3);
            var pending = Game.GetWaterTower(CurrentTime);
            Require(pending.Rewards is [{ Id: 14968, Count: 1 }] && pending.HarvestCount == 0 &&
                Game.GiftInventory.GetValueOrDefault(14968) == 0, "opening the archway preview locks the roll before granting the item");
            Tap(new(700,273));
            yield return true;
            Capture("water-tower-forfeit-confirmation");
            Tap(new(613,464));
            Require(WaterTowerRewardOpen && Game.GetWaterTower(CurrentTime).Rewards.SequenceEqual(pending.Rewards),
                "declining to discard leaves the very same unclaimed object");
            File.WriteAllLines(record, [testTime.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture),
                site.X.ToString(), site.Y.ToString(), Game.Experience.ToString(), Game.Coins.ToString(),
                Game.BonusCurrency.ToString(), Game.OwnedCount(14968).ToString()]);
            Console.WriteLine($"Saved before receiving prize 14968 at {site}, {testTime:O}, XP={Game.Experience}, coins={Game.Coins}, shells={Game.BonusCurrency}.");
            yield break;
        }
        long[] expected = File.ReadAllLines(record).Select(long.Parse).ToArray();
        var homeSite = new Tile((int)expected[1], (int)expected[2]);
        var loaded = Game.GetWaterTower(CurrentTime);
        Require(loaded.Site == homeSite && !loaded.Expired && Game.Coins == expected[4] && Game.BonusCurrency == expected[5] &&
            !Game.CanWaterNpcTower("silt", CurrentTime) && !Game.CanWaterNpcTower("lele", CurrentTime),
            "the cold process restores the tower, both NPC visits and the exact currency balances");
        if (mode == "water-tower-cancel-reload")
        {
            Require(loaded is { HarvestCount: 1, Water: 0, Ready: false } && Game.WaterTowerDraftId == 0 &&
                Game.InventoryCount(14968) == 0 && !Game.CanSelectConstruction(14968) && Game.OwnedCount(14968) == expected[6],
                "canceled water-tower prize cannot return after a restart");
            yield break;
        }
        if (mode == "water-tower-placed")
        {
            Tile destination = new((int)expected[7], (int)expected[8]);
            Require(loaded.Water == 0 && loaded.HarvestCount == 1 && loaded.Rewards.Count == 0 &&
                Game.Experience == expected[9] && Game.GetStructureId(destination) == 14968 && Game.OwnedCount(14968) == expected[6] + 1 &&
                Game.GiftInventory.GetValueOrDefault(14968) == 0, "third process restores exactly one archway and a settled tower");
            Tap(ToScreen(homeSite));
            yield return true;
            Require(InWaterTower && !WaterTowerRewardOpen && Game.GetWaterTower(CurrentTime).HarvestCount == 1,
                "reopening the settled tower cannot replay the prize");
            Capture("water-tower-settled-reload");
            Console.WriteLine($"Cold reloaded tower {homeSite} and placed gift {destination} with exactly one harvest.");
            yield break;
        }
        Require(loaded.Ready && loaded.HarvestCount == 0 && loaded.Rewards is [{ Id: 14968, Count: 1 }] &&
            Game.Experience == expected[3] && Game.GiftInventory.GetValueOrDefault(14968) == 0,
            "cold restart keeps the locked prize without issuing it early");
        Rect flag = WaterTowerFlagAt(homeSite) ?? throw new InvalidOperationException("No collect flag on the reloaded mature tower");
        yield return true;
        Capture("water-tower-ready-world-flag");
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        ReadyTowerPreview();
        yield return true;
        MatchScreenArt(Capture("water-tower-prize-reload"), "WaterTower_14968", 476, 344, 3);
        Tap(new(512,486));
        Require(InManor && EditingObject && Game.SelectedConstructionId == 14968 && Game.WaterTowerDraftId == 14968 &&
            Game.InventoryCount(14968) == 0 && Game.GetWaterTower(CurrentTime).HarvestCount == 1,
            "claiming one archway completes one harvest and opens direct map placement");
        yield return true;
        Capture("water-tower-gift-preview");
        if (mode == "water-tower-cancel")
        {
            TapEditTool(2);
            yield return true;
            Require(InManor && !EditingObject && Game.InventoryCount(14968) == 0 && Game.WaterTowerDraftId == 0 &&
                Game.OwnedCount(14968) == expected[6] && !Game.CanSelectConstruction(14968),
                "mode 16 exits immediately without placing or storing the archway");
            Capture("water-tower-cancelled");
            yield break;
        }
        var placed = TowerPlacementPoint(14968);
        PlaceOnMap(placed);
        for (int i = 0; i < 120 && Game.GetLand(placed) != LandStage.Ready; i++) base.OnUpdate(TimeSpan.FromSeconds(.2));
        Require(Game.GetStructureId(placed) == 14968 && Game.OwnedCount(14968) == expected[6] + 1 &&
            Game.GiftInventory.GetValueOrDefault(14968) == 0 && Game.GetWaterTower(CurrentTime).HarvestCount == 1 &&
            Game.Coins == expected[4] && Game.BonusCurrency == expected[5], "one map prize placed with no second charge or harvest");
        yield return true;
        Capture("water-tower-archway-placed");
        File.AppendAllLines(record, [placed.X.ToString(), placed.Y.ToString(), Game.Experience.ToString()]);
        Console.WriteLine($"Claimed and placed one tower archway directly at {placed}.");
    }
}
