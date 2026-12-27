using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Client.Story;
using MoleWorld.Client.Tasks;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool FestivalSession { get; init; }

    private IEnumerable<bool> VerifyFestivals()
    {
        static bool DateOpens(int year, int month, int day) => FestivalCalendar.CanRead(2, new(year, month, day), false);
        Require(DateOpens(2026, 6, 19) && !DateOpens(2026, 6, 18) && !DateOpens(2026, 6, 20), "2026 regular fifth-month festival");
        Require(DateOpens(2009, 5, 28) && !DateOpens(2009, 6, 27) && DateOpens(2012, 6, 23), "leap fifth and leap fourth month");
        Require(FestivalCalendar.DragonBoatDate(1900) == null && FestivalCalendar.DragonBoatDate(2101) == null &&
            FestivalCalendar.DragonBoatDate(1901).HasValue && FestivalCalendar.DragonBoatDate(2100).HasValue &&
            !FestivalCalendar.CanRead(2, DateOnly.MaxValue, false) && !FestivalCalendar.CanRead(2, DateOnly.MinValue, false),
            "lunar table boundaries");
        Require(FestivalCalendar.LocalDate(DateTimeOffset.MaxValue) == DateOnly.MaxValue &&
            FestivalCalendar.LocalDate(DateTimeOffset.MinValue) == DateOnly.MinValue &&
            !FestivalCalendar.CanRead(3, new(2026, 6, 19), false), "bounded UTC+8 conversion and club gate");

        testTime = new(2026, 3, 7, 15, 59, 0, TimeSpan.Zero);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var farm = FarmGame.CreateEstate(scene.Map, CurrentTime.AddMinutes(-20), scene.InitialObjects.Select(o => o with { Crop = 0 }));
        SetFixtureBalance(farm, experience: 11_350);
        Require(
            farm.EnrollWhaleEvent(CurrentTime.AddMinutes(-20)) && farm.StartEventQuest(ManorEvent.Whale, CurrentTime.AddMinutes(-20)) &&
            farm.StartEventQuest(ManorEvent.Club, CurrentTime.AddMinutes(-20)), "two independent accepted commissions");
        Storage!.UserData.Write("manor/home.bin", farm.Save());
        var archive = StoryJournal.Load(art.Data("StoryJournal"));
        Require(archive.SelectChapter("farm", 2) && archive.Next(), "manual journal bookmark fixture");
        byte[] bookmark = archive.SaveBookmark();
        Storage.UserData.Write("manor/story-bookmark.json", bookmark);
        Tap(new(512, 686)); if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        byte[] campaign = Storage.UserData.Read("manor/home-story.bin")!;
        int baseline = Game.Experience;
        Require(InManor && Game.EventProgress(ManorEvent.Whale) == 1 && Game.EventProgress(ManorEvent.Club) == 0, "dispatch matured once");
        Key(KeyCode.Tab); Key((KeyCode)'A'); Tap(new(279, 394));
        yield return true;
        Tap(new(279, 199)); Require(ActiveFestival == null, "UTC+8 March 7 not open");
        testTime = testTime.AddMinutes(1);
        yield return true;
        Tap(new(279, 199)); Require(ActiveFestival?.Chapter is { Series: "vip", Id: 1 } && ActiveFestival.StepCount == 5, "midnight unlock");
        for (int i = 0; i < 5; i++) Key(KeyCode.Right);
        Require(ActiveFestival == null, "finish exactly five lines");
        testTime = new(2026, 3, 12, 1, 0, 0, TimeSpan.Zero);
        yield return true;
        Tap(new(279, 199)); Require(ActiveFestival == null, "previous festival closed");
        Key(KeyCode.Down); Key(KeyCode.Return);
        Require(ActiveFestival?.Chapter is { Series: "vip", Id: 2 } && ActiveFestival.StepCount == 2, "arbor day by keyboard");
        Key(KeyCode.Escape);
        testTime = new(2026, 6, 18, 16, 0, 0, TimeSpan.Zero);
        yield return true;
        Capture("festival-calendar");
        Tap(new(279, 329));
        Require(ActiveFestival?.Chapter is { Series: "time", Id: 1 } && ActiveFestival.StepCount == 8, "Dragon Boat Festival opened");
        for (int i = 0; i < 6; i++) { Tap(new(737, 716)); Tap(new(737, 716)); }
        Tap(new(470,252));
        yield return true;
        Require(ActiveFestival?.Current.Text.Contains("屈原", StringComparison.Ordinal) == true, "seventh source line");
        Capture("festival-dragon-boat");
        Key(KeyCode.Left); Key(KeyCode.Right); Key(KeyCode.Right); Key(KeyCode.Right);
        Require(ActiveFestival == null && !InManor, "full chapter returns to calendar");
        int shells = Game.BonusCurrency;
        Tap(new(279, 458));
        yield return true;
        var spring = Capture("spring-poem-first-chapter");
        MatchScreenArt(spring, "SpringPoemBoard", 218, 71, 9, new(180, 20, 500, 120));
        MatchScreenArt(spring, "SpringPoemPlayDisabled", 737, 627, 9);
        MatchScreenArt(spring, "SpringPoemArrowOff", 431, 536, 9);
        Tap(new(447, 554)); Key(KeyCode.Right); Tap(new(784, 673));
        yield return true;
        Require(ActiveSpring?.Chapter == 0 && PlayingStoryAsset == null && Game.SpringStarted, "No skipping a missing score.");
        Key(KeyCode.Return); yield return true;
        MatchScreenArt(Capture("spring-poem-rules"), "SpringPoemRules", 196, 135, 9, new(50, 20, 485, 392));
        Tap(new(842, 125)); Key(KeyCode.Escape);
        Require(Game.BonusCurrency == shells && Game.Experience == baseline && ActiveFestival == null && !InManor,
            "the score returns to the calendar without granting any wallet rewards");
        Tap(new(35, 384));
        Tap(new(279, 264));
        for (int read = 0; read < 2; read++)
        {
            Tap(new(711, 480));
            Require(ActiveFestival?.Chapter is { Series: "vip", Id: 3 } && ActiveFestival.StepCount == 4 &&
                ActiveFestival.StepIndex == 0, "repeatable member introduction");
            if (read == 0) { Tap(new(470,252)); yield return true; Capture("festival-club-story"); }
            Key(KeyCode.Escape);
        }
        Key(KeyCode.Escape);
        Require(InManor && Game.ActiveQuestId == 1 && Game.Experience == baseline && Game.EventAccepted(ManorEvent.Club) &&
            Game.EventAccepted(ManorEvent.Whale) && Game.EventProgress(ManorEvent.Club) == 0 && Game.EventProgress(ManorEvent.Whale) == 1,
            "reading leaves both earned quest states and experience untouched");
        Key((KeyCode)'J'); Key(KeyCode.Escape);
        Require(Storage.UserData.Read("manor/story-bookmark.json")!.SequenceEqual(bookmark) &&
            Storage.UserData.Read("manor/home-story.bin")!.SequenceEqual(campaign), "ordinary reader and campaign bookmarks preserved");
        Console.WriteLine("D3D11 festival calendar: dated chapters, repeatable club story, Spring Poem score and rules, and independent saved progress passed.");
    }
}
