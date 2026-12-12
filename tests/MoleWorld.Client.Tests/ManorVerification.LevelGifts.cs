using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? LevelGiftSession { get; init; }

    private IEnumerable<bool> VerifyLevelGifts(bool reloadGift)
    {
        bool level18 = LevelGiftSession == "level-gifts-839";
        if (!reloadGift)
        {
            using var art = new ManorContent(Resources);
            var scene = ManorScene.Load(art.Data("Manor_home"));
            var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
            int xp = level18 ? 267750 : 1194250;
            SetFixtureBalance(fixture, experience: xp);
            fixture.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
            SetFixtureBalance(fixture, experience: xp);
            Require(fixture.Level == (level18 ? 18 : 25) && fixture.CouponCount(100014) == 0,
                "the funded estate has unclaimed level gifts");
            Storage!.UserData.Write("manor/home.bin", fixture.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        var arrival = (Game.Coins, Game.Experience, Game.BonusCurrency);
        Key(KeyCode.Tab);
        Key((KeyCode)'A');
        yield return true;
        if (!reloadGift && !level18) Capture("level-gifts-activity");
        Tap(new(275, 458));
        yield return true;
        string baseline = Path.Combine(runRoot, "gift-wallet-before.txt");
        if (level18)
        {
            Require(Game.Level == 18 && Game.Experience == 267750 && Game.CouponCount(100014) == 0 &&
                arrival == (Game.Coins, Game.Experience, Game.BonusCurrency) &&
                Game.CanClaimLevelGift(5) && Game.CanClaimLevelGift(10) && Game.CanClaimLevelGift(15) && !Game.CanClaimLevelGift(20),
                "Level-18 estate opens with three earned, unclaimed tiers and no automatic credit");
            Capture("level-gifts-18-before-claim");
            Tap(new(593, 564)); yield return true;
            Require(Game.CouponCount(100014) == 30 && Game.Coins == arrival.Coins + 800 && Game.Experience == arrival.Experience + 800 &&
                Game.BonusCurrency == arrival.BonusCurrency + 6 && Storage!.UserData.Read("manor/home.bin") is { } saved &&
                FarmGame.TryLoad(Game.Map, saved, CurrentTime, out var reloaded) && !reloaded.ClaimLevelGift(15) && reloaded.CanClaimLevelGift(5),
                "first manual claim from the level-18 fixture writes a durable level-gift receipt");
        }
        else if (!reloadGift)
        {
            var coins = Game.Coins;
            var shells = Game.BonusCurrency;
            var xp = Game.Experience;
            File.WriteAllLines(baseline, [coins.ToString(), xp.ToString(), shells.ToString()]);
            Capture("level-gifts-first");
            Tap(new(263, 564));
            Tap(new(263, 564));
            yield return true;
            Require(Game.HasClaimedLevelGift(5) && Game.Experience == xp + 200 && Game.Coins == coins + 200 &&
                Game.BonusCurrency == shells + 2 && Game.CouponCount(100014) == 10, "double tap pays all four assets once");
            Capture("level-gifts-claimed");
            foreach (int x in new[] { 428, 593, 758 }) Tap(new(x, 564));
            yield return true;
            Require(Game.FirstVisibleLevelGift == 4 && Game.CouponCount(100001) == 8, "four settled lower tiers expose high tiers");
            Capture("level-gifts-second");
            Tap(new(428, 564));
            Require(!Game.HasClaimedLevelGift(30) && Game.CouponCount(100004) == 0, "locked level 30 does not mutate the wallet");
            Key(KeyCode.Return);
            yield return true;
            Require(Game.HasClaimedLevelGift(25) && Game.CouponCount(100014) == 110 &&
                Game.Coins == coins + 3400 && Game.BonusCurrency == shells + 34 && Game.Experience == xp + 5000, "actual keyboard claim pays tier 25");
        }
        else
        {
            var before = (Game.Coins, Game.Experience, Game.BonusCurrency, Game.CouponCount(100014));
            Tap(new(263, 564));
            Key(KeyCode.Return);
            yield return true;
            var opening = File.ReadAllLines(baseline).Select(int.Parse).ToArray();
            Require(Game.FirstVisibleLevelGift == 4 && Game.HasClaimedLevelGift(25) && Game.Experience == opening[1] + 5000 &&
                Game.Coins == opening[0] + 3400 && Game.BonusCurrency == opening[2] + 34 &&
                Game.CouponCount(100001) == 8 && Game.CouponCount(100014) == 110 &&
                before == (Game.Coins, Game.Experience, Game.BonusCurrency, Game.CouponCount(100014)),
                "fresh process restores wallet and blocks both repeated input paths");
            Capture("level-gifts-reloaded");
        }
        Key(KeyCode.Escape); yield return true;
        Require(!InManor, "first back returns to the activity directory");
        Tap(new(986, 35)); yield return true;
        Require(InManor, "close returns to the estate");
        if (level18) Capture("level-gifts-return-jade");
        Console.WriteLine($"D3D11 {LevelGiftSession} passed, XP {Game.Experience}, coins {Game.Coins}, shells {Game.BonusCurrency}, jade {Game.CouponCount(100014)} / {Game.CouponCount(100001)}.");
    }
}
