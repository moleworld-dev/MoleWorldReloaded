using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? YieldCardSession { get; init; }

    private IEnumerable<bool> VerifyYieldCard(bool reloadCard)
    {
        const int cardId = 20203;
        var purchaseTime = new DateTimeOffset(2026, 1, 8, 8, 0, 0, TimeSpan.FromHours(8));
        testTime = reloadCard ? purchaseTime.AddMinutes(1) : purchaseTime;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var bed = scene.InitialObjects.Single(o => o.Id == FarmGame.LandId).Site;
        var potato = ManorCatalog.Default.FindItem(FarmGame.PotatoId)!;
        var card = ManorCatalog.Default.FindItem(cardId)!;
        string receipt = Path.Combine(runRoot, "yield-card-before-purchase.txt");
        Require(potato is { RewardGold: 4, RewardExperience: 8, BuildSeconds: 300 } &&
            card is { CostVipGold: 3, WiltSeconds: 10800, RewardGold: 120 }, "original potato and three-hour gold card values");

        if (!reloadCard)
        {
            // A mature potato on the original starter field makes the first harvest reproducible.
            PrepareResidentCampaign();
            var farm = FarmGame.CreateEstate(scene.Map, purchaseTime, scene.InitialObjects.Select(o =>
                o.Site == bed ? o with { Crop = potato.Id, AgeSeconds = potato.BuildSeconds } : o));
            Require(farm.BeginFishing() && farm.CompleteFishing(1, 950), "fund the isolated estate through game rewards");
            farm.UpdateAchievements(0);
            Storage.UserData.Write("manor/home.bin", farm.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.GetPlot(bed, CurrentTime) == CropStage.Mature, "enter the saved manor with a harvestable potato");

        if (!reloadCard)
        {
            int shells = Game.BonusCurrency, beans = Game.Coins, xp = Game.Experience;
            Require(shells >= card.CostVipGold && Game.Level >= potato.Level, "eligible fixture can afford the card and plant potatoes");
            File.WriteAllLines(receipt, [shells.ToString(), beans.ToString(), xp.ToString()]);
            Tap(new(946, 711));
            SelectStoreItem(cardId);
            yield return true;
            var icon = art.Catalog.Icon(cardId)!.Value;
            MatchScreenArt(Capture("manor-card-shelf"), icon.Id, 54 + (207 - icon.Source.Width) / 2,
                350 + (207 - icon.Source.Height) / 2, 5, icon.Source);
            Tap(new(266, 683)); yield return true;
            int[] prompt = Capture("manor-card-purchase");
            MatchScreenArt(prompt, "TravelConfirm", 386, 438, 8);
            Require(Game.BonusCurrency == shells, "showing the purchase price has not yet spent shells");
            Tap(new(447, 464)); yield return true;
            Require(InManor && Game.BonusCurrency == shells - 3 && Game.Coins == beans && Game.Experience == xp &&
                Game.GetActiveBoostCard(false, CurrentTime) == cardId && Game.BoostCardRemainingSeconds(false, CurrentTime) == 10800,
                "buying once pays three shells without converting them to beans or XP");
            int[] active = Capture("manor-card-clock");
            MatchScreenArt(active, "HudMultiplierGold", 10, 404, 5);
            MatchMapAmount(art, active, new(512, 384 - 2 * scene.TileHeight), "FieldShell", "-3");
            Tap(new(946, 711));
            SelectStoreItem(20204);
            Tap(new(266, 683)); yield return true;
            MatchScreenArt(Capture("manor-card-already-active"), "TravelConfirm", 459, 438, 8);
            Require(!InManor && Game.BonusCurrency == shells - 3 && Game.GetActiveBoostCard(false, CurrentTime) == cardId,
                "a card of the same type stays locked, including when the second card is too expensive");
            Key(KeyCode.Escape);
            Key(KeyCode.Escape);
            Console.WriteLine($"Bought {card.Name} at {purchaseTime:O} for 3 shells ({shells} -> {Game.BonusCurrency}); beans={beans}, XP={xp}.");
            yield break;
        }

        int[] original = File.ReadAllLines(receipt).Select(int.Parse).ToArray();
        Require(Game.BonusCurrency == original[0] - 3 && Game.Coins == original[1] && Game.Experience == original[2] &&
            Game.GetActiveBoostCard(false, CurrentTime) == cardId && Game.BoostCardRemainingSeconds(false, CurrentTime) == 10740 &&
            Game.GetActiveBoostCard(true, CurrentTime) == 0,
            "fresh process restores the paid purchase before harvest");
        void Collect(int gold)
        {
            int beans = Game.Coins, xp = Game.Experience, count = Game.Potatoes;
            Rect flag = CropFlagAt(bed);
            Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
            Require(Game.Potatoes == count + 1 && Game.GetPlantId(bed) == 0 &&
                Game.Coins == beans + gold && Game.Experience == xp + 8 && Game.BonusCurrency == original[0] - 3,
                $"one potato flag grants exactly {gold} beans and 8 XP");
            Console.WriteLine($"{CurrentTime:O} potato harvest: beans {beans} -> {Game.Coins}; XP {xp} -> {Game.Experience}; potatoes {count} -> {Game.Potatoes}.");
        }

        Collect(5); yield return true;
        int[] boosted = Capture("manor-card-boosted-harvest");
        MatchScreenArt(boosted, "HudMultiplierGold", 10, 404, 5);
        testTime = purchaseTime.AddSeconds(card.WiltSeconds - potato.BuildSeconds);
        base.OnUpdate(TimeSpan.FromMilliseconds(20));
        Tap(ToScreen(bed)); yield return true;
        Require(ChoosingSeed, "the harvested field opens the seed list");
        for (int i = 0; i < 10 && FocusedFieldSeedId != potato.Id; i++) Key(KeyCode.Down);
        Require(FocusedFieldSeedId == potato.Id, "select the same potato for the comparison harvest");
        Key(KeyCode.Return); yield return true;
        Require(InManor && Game.GetPlantId(bed) == potato.Id, "plant the comparison potato in the same field");
        testTime = purchaseTime.AddSeconds(card.WiltSeconds);
        base.OnUpdate(TimeSpan.FromMilliseconds(20));
        Require(Game.GetActiveBoostCard(false, CurrentTime) == 0 && Game.BoostCardRemainingSeconds(false, CurrentTime) == 0,
            "the gold card expires at the original three-hour deadline");
        if (Game.FieldWorkers.TryGetValue(bed, out var job))
        {
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(job.EndsAt);
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
        }
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Mature, "the second potato matures after its own growth interval");
        Collect(4); yield return true;
        Require(Changed(boosted, Capture("manor-card-expired-harvest"), new(10, 404, 78, 86)) > 1200,
            "the three-hour effect icon also disappears from the estate");
    }
}
