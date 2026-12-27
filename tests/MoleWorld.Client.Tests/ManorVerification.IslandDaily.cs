using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? IslandDailySession { get; init; }

    private IEnumerable<bool> VerifyIslandDaily(bool resume)
    {
        IslandSave Read() => ReadAccountIsland();
        using var art = new ManorContent(Resources);
        testTime = new(2026, 3, 1, 0, 0, 0, TimeSpan.FromHours(8));
        if (!resume)
        {
            var map = JsonSerializer.Deserialize(art.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
            VerifyIslandDailyRules(map, testTime.ToUnixTimeSeconds());
            var scene = ManorScene.Load(art.Data("Manor_home"));
            var farm = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
            farm.ApplyIslandAccountChange(0, 0, IslandStoryLevelXp(18) - farm.Experience);
            Storage!.UserData.Write(IslandFixtureEstate, farm.Save());
            Require(ReadIslandEstate().GoldenIslandSave == null, "No island fixture may seed the starter shop or commission.");
        }
        else testTime = DateTimeOffset.FromUnixTimeSeconds(Read().Shops[0].SaleReady);
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && (resume ? Game.Level >= 18 : Game.Level == 18), "Original mainland travel eligibility.");
        Key((KeyCode)'T'); Tap(new(96, 433)); Tap(new(447, 464));
        if (!resume) FinishIslandStory(1);
        yield return true;
        Require(!InManor, "Island reached by plane.");
        string opening = Path.Combine(runRoot, "island-daily-opening.txt");
        if (!resume) File.WriteAllLines(opening, [Read().Coins.ToString(), Read().Experience.ToString()]);
        // Island ledger / village / Daily. Returning to this ledger after accepting leaves it interactive.
        OpenIslandLedgerFromStore();
        if (!resume)
        {
            Tap(new(797, 425));
            yield return true;
            Require(Read().DailyQueue is [1, _, _] && !Read().DailyAccepted, "Fresh fruit shop offers watermelon.");
            Capture("golden-island-daily-offer");
            Tap(new(893, 643));
            Require(Read().DailyAccepted && Read().DailyProgress == 0, "Accept original offer by touch.");
            Tap(new(185, 320));
            long hiredAt = Read().HireReady;
            Require(hiredAt - CurrentTime.ToUnixTimeSeconds() == 21600, "Actual six-hour employment.");
            testTime = DateTimeOffset.FromUnixTimeSeconds(hiredAt);
            yield return true;
        }
        else Require(Read().DailyAccepted && Read().DailyProgress == 7 && Read().DailyClaims == 0, "Saved seventh sale.");
        Tap(new(505, 195));
        if (!resume)
        {
            for (int n = 0; n < 8; n++)
            {
                Tap(new(182, 486));
                long due = Read().Shops[0].SaleReady;
                Require(due - CurrentTime.ToUnixTimeSeconds() == 300 && Read().DailyProgress == n, "Only a paid sale starts the original clock.");
                Tap(new(182, 486));
                Require(Read().Shops[0].SaleReady == due && Read().DailyProgress == n, "Early collection does not count.");
                if (n == 7) break;
                testTime = DateTimeOffset.FromUnixTimeSeconds(due);
                Tap(new(182, 486));
                Require(Read().DailyProgress == n + 1, "Each completed watermelon sale counts once.");
            }
            Key((KeyCode)'J');
            yield return true;
            Capture("golden-island-daily-progress");
            Console.WriteLine("D3D11 island daily: hired starter clerk, collected seven paid watermelon sales, saved eighth sale in progress.");
            yield break;
        }
        Tap(new(182, 486));
        var before = Read();
        var wallet = File.ReadAllLines(opening).Select(int.Parse).ToArray();
        Require(before.DailyProgress == 8 && before.Experience == wallet[1] + 8 * 32 && before.Coins == wallet[0] + 8 * (59 - 50), "Eight VIP3 watermelon sales paid 32 XP and 59 coins each.");
        Key((KeyCode)'J'); yield return true;
        MatchScreenArt(Capture("golden-island-daily-receipt"), "QuestXp", 394, 677, 9);
        Require(Read().DailyClaims == 0 && Read().Coins == before.Coins,
            "Opening the reward description does not collect it.");
        Tap(new(893, 703)); yield return true;
        var paid = Read();
        Require(paid.DailyClaims == 1 && paid.DailyCursor == 1 && !paid.DailyAccepted &&
            paid.Experience == before.Experience + 480 && paid.Coins == before.Coins + 100 && paid.Potatoes == before.Potatoes, "480 XP and 100 ordinary island coins.");
        Require(ActiveIslandView?.InIslandDaily == false, "One confirmation posts and closes the daily quest.");
        Key(KeyCode.Escape);
        Tap(new(860, 128)); Key(KeyCode.Escape);
        Require(InManor && Read().Coins == paid.Coins && Read().Experience == paid.Experience, "Receipt dismissal and exit preserve a single award.");
        Console.WriteLine("D3D11 island daily: resumed eighth sale, posted 480 XP and 100 coins once, returned to mainland.");
    }

    private static void VerifyIslandDailyRules(IslandMap map, long start)
    {
        var rows = map.Economy.Daily!;
        Require(rows.Select(j => j.Id).SequenceEqual(Enumerable.Range(1, 15)) &&
            rows[9].Targets.SequenceEqual(new[] { 14236, 14237 }) && rows[6].Targets.Single() == 22008, "All 15 original DailyQuestHV rows.");
        long now = start;
        var game = new GoldenIslandGame(map, "{}", clock: () => now);
        // Choose an ordinary day that offers the two-petal order. Old JSON contains no daily fields.
        for (int i = 0; i < 7; i++, now += 86400)
        {
            game.OpenDaily(now);
            if (game.State.DailyQueue.Contains(6)) break;
        }
        int day = game.State.DailyDay;
        Require(game.SkipDaily(day, 1, now) && game.CurrentDaily?.Id == 6, "Skip creates no claim.");
        void PlacePetals()
        {
            int before = game.State.Decor.Count;
            game.ChooseDecor(game.Decor(32016));
            foreach (var tile in map.Walkable.Select(IslandTile.Read).OrderBy(t => System.Numerics.Vector2.DistanceSquared(t.Center, game.Position)))
            {
                game.ToPoint(tile.Center);
                while (game.Walking) game.Step(1);
                if (game.State.Decor.Count == before + 1) return;
            }
            throw new InvalidOperationException("Could not buy original petals on an open island tile.");
        }
        PlacePetals();
        Require(game.AcceptDaily(day, 6, now) && game.State.DailyProgress == 0, "Pre-existing nonunique decor is not new daily progress.");
        PlacePetals();
        Require(game.State.DailyProgress == 1 && !game.ClaimDaily(day, 6, now), "One purchase of two is insufficient.");
        game = new(map, game.ExportSave(), clock: () => now);
        PlacePetals();
        Require(game.State.Coins == 61_700 && game.State.DailyProgress == 2 && game.ClaimDaily(day, 6, now) &&
            !game.ClaimDaily(day, 6, now), "Three 300-coin purchases, two during the commission, reward once.");

        now = start;
        game = new(map, null, clock: () => now);
        for (int i = 0; i < 6; i++, now += 86400)
        {
            game.OpenDaily(now);
            if (game.State.DailyQueue.Contains(12)) break;
        }
        day = game.State.DailyDay;
        Require(game.SkipDaily(day, 1, now) && game.SkipDaily(day, game.CurrentDaily!.Id, now) &&
            game.CurrentDaily?.Id == 12 && !game.AcceptDaily(day, 12, now), "Work needs one available real island worker.");
        game.Hire(now);
        now = game.State.HireReady;
        Require(game.AcceptDaily(day, 12, now) && game.AvailableStaff == 0 && game.DailyStaff == 1, "Worker reserved after hiring.");
        game.Trade(game.State.Shops[0], now);
        Require(game.State.Shops[0].SaleReady == 0, "Cannot assign the same worker to a store.");
        long due = game.State.DailyWorkReady;
        now = due - 1;
        Require(!game.ClaimDaily(day, 12, now), "No early reward.");
        game = new(map, game.ExportSave(), clock: () => now);
        var waiting = game.ExportSave();
        now++;
        int xp = game.State.Experience;
        Require(game.ClaimDaily(day, 12, now) && game.AvailableStaff == 1 && game.State.Experience == xp + 160, "Exactly two hours; worker released.");
        game = new(map, game.ExportSave(), clock: () => now);
        Require(!game.ClaimDaily(day, 12, now) && game.State.DailyClaims == 4, "Reloaded work receipt cannot be claimed again.");
        game = new(map, waiting, clock: () => now);
        var tomorrow = DateTimeOffset.FromUnixTimeSeconds(now).ToOffset(TimeSpan.FromHours(8)).Date.AddDays(1);
        now = new DateTimeOffset(tomorrow, TimeSpan.FromHours(8)).ToUnixTimeSeconds() - 1;
        game.OpenDaily(now);
        Require(game.State.DailyDay == day && game.State.DailyProgress == 1, "Still collectible at 23:59:59.");
        now++;
        Require(!game.ClaimDaily(day, 12, now) && game.State.DailyDay == day + 1 && !game.State.DailyAccepted &&
            game.AvailableStaff == 1 && game.State.Experience == xp && game.State.DailyClaims == 0, "UTC+8 midnight expires stale offer.");
        Require(!game.AcceptDaily(day + 1, game.CurrentDaily!.Id, now - 1), "Rolling the device clock back cannot accept a future queue.");
    }
}
