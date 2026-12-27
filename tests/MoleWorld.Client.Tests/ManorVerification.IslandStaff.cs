using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine.Input;
using System.Text.Json;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandStaffPrompts(bool low, Action travel)
    {
        using var content = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(content.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
        long Now() => shopTestTime.ToUnixTimeSeconds();
        Require(Game.BeginFishing() && Game.CompleteFishing(1, IslandStoryLevelXp(32) - Game.Experience), "Unlock Golden Island.");
        var seed = new GoldenIslandGame(map, null, Game.Experience, Now);
        int shells = low ? 4 : 5;
        foreach (var medal in seed.Achievements) seed.State.MedalDates[medal.Id] = Now();
        seed.State.Expansion = 4;
        seed.State.HouseLevel = 3;
        seed.State.Staff = 0;
        seed.State.ShipReady = true;
        seed.State.HasCollected = seed.State.CactusQuestDone = true;
        seed.State.NextQuest = 9;
        seed.State.AcceptedBranQuest = 0;
        // Let the reader migrate to the chapter for quest 9, as in the dispatch fixture.
        seed.State.Story = null;
        seed.OpenDaily(Now());
        seed.State.DailyQueue = [12];
        seed.State.Coins = 40_000;
        seed.State.Potatoes = shells;
        InstallIslandFixture(seed.State);
        travel();
        yield return true;
        var view = ActiveIslandView!;
        void CheckPrompt(string source)
        {
            var frame = Capture("need-" + source);
            MatchScreenArt(frame, "TravelConfirm", low ? 386 : 459, 438, 8);
            if (low) MatchScreenArt(frame, "TravelCancel", 551, 438, 8);
        }
        void CheckUnchanged()
        {
            var s = ReadAccountIsland();
            Require(!view.InApartment && !view.InIslandStore && s.Staff == 0 && s.Potatoes == shells && s.CafeJobs.Count == 0 &&
                !s.DailyAccepted && s.DispatchReady == 0 && s.SailReady == 0, "No island sale, hire, reservation or departure");
        }
        void Confirm() => Tap(new(low ? 447 : 520,464));
        if (!view.InBranQuest)
        {
            var p = view.IslandResidentTouchPoint(101);
            view.Pan((int)MathF.Round(510-p.X), (int)MathF.Round(400-p.Y));
            Tap(view.IslandResidentTouchPoint(101));
        }
        if (!view.InBranQuest) Capture("staff-missing-bran");
        Require(view.InBranQuest, $"work quest 9, story={InIslandStory}");
        Key(KeyCode.Return);
        yield return true;
        CheckPrompt("bran");
        Confirm();
        Require(!view.InBranQuest, "the offer closed before the worker check");
        CheckUnchanged();

        view.OpenIslandDaily();
        Key(KeyCode.Return);
        yield return true;
        CheckPrompt("daily");
        Key(KeyCode.Return);
        Require(!view.InIslandDaily, "dismiss daily notice");
        CheckUnchanged();

        OpenIslandLedgerFromStore();
        Tap(new(796,523));
        var flag = view.CafeFlagBounds();
        Tap(new(flag.X + flag.Width/2, flag.Y + flag.Height/2));
        Tap(new(850,419));
        yield return true;
        CheckPrompt("cafe");
        if (low)
        {
            Tap(new(612,464));
            Require(view.InCafe, "decline in the cafe");
            Tap(new(850,419));
        }
        Confirm();
        Require(view.InCafe, "the list stays open");
        CheckUnchanged();
        Key(KeyCode.Escape);
        LocateWestDock();
        var ship = view.ShipFlagBounds();
        Tap(new(ship.X + ship.Width/2, ship.Y + ship.Height/2));
        Tap(new(808,452));
        Tap(new(990,363));
        yield return true;
        CheckPrompt("ship");
        Confirm();
        Require(view.InShipWindow, "keep the selected chart");
        CheckUnchanged();
        Key(KeyCode.Escape);
        Require(!view.InShipWindow, "the notice consumed just one click");
        Console.WriteLine($"Four staffing prompts agree at {shells} shells. The island has no product 19001.");
    }
}
