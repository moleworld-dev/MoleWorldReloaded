using WindEngine.Input;
using WindEngine.Audio.Playback;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? MusicHallSession { get; init; }

    private IEnumerable<bool> VerifyMusicHall(bool fromDisk)
    {
        Tile hall = new(94, 9);
        testTime = new DateTimeOffset(new DateTime(2026, 11, 26, 11, 0, 0, DateTimeKind.Local));
        if (!fromDisk)
        {
            using var art = new ManorContent(Resources);
            var map = ManorScene.Load(art.Data("Manor_home")).Map;
            var fixture = FarmGame.CreateEstate(map, CurrentTime, [new(hall, FarmGame.MusicHallId, 0, 0, 0)]);
            fixture.BeginFishing(); fixture.CompleteFishing(0, 500000);
            fixture.UpdateAchievements(0);
            typeof(FarmGame).GetProperty(nameof(Game.Coins))!.SetValue(fixture, 10000);
            typeof(FarmGame).GetProperty(nameof(Game.BonusCurrency))!.SetValue(fixture, 10);
            Storage!.UserData.Write("manor/home.bin", fixture.Save());
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(Audio != null, "Windows sound device is available");
        if (fromDisk)
        {
            Require(Game.CurrentRecord == 2 && Game.OwnsRecord(1) && Game.OwnsRecord(2) &&
                PlayingVillageAsset == "MusicHall_BGM_002", "relaunch restores record and playback without visiting the hall");
            Key((KeyCode)'T'); Tap(new(96, 433)); Tap(new(447, 464)); yield return true;
            Require(InIslandStory && PlayingStoryAsset == "STORY_001" && PlayingVillageAsset == null,
                "new island opens with the source story music and pauses the home record");
            FinishIslandStory(1); yield return true;
            Require(PlayingVillageAsset == "VillageBgm134" && Game.CurrentRecord == 2, "island day music preserves the manor choice");
            testTime = testTime.AddHours(9); base.OnUpdate(TimeSpan.FromMilliseconds(20));
            Require(PlayingVillageAsset == "VillageBgm136", "island night music");
            // The lower-left HUD icon opens Friends. Pan northeast to the return plane itself.
            void Mouse(int x, int y, InputButtonState button) => Input.Dispatch(InputEvent.Mouse(new(
                new InputPoint(Viewport.Transform.LogicalToPixels(x, y)), button, InputButtonState.Released, 0)));
            Mouse(850, 240, InputButtonState.Pressed);
            Mouse(120, 620, InputButtonState.Pressed);
            Mouse(120, 620, InputButtonState.Released);
            yield return true;
            Tap(new(815, 372)); yield return true;
            Require(InManor && PlayingVillageAsset == "MusicHall_BGM_002", "return from the plane restores the chosen record");
            testTime = testTime.AddHours(-9);
            Tap(ToScreen(hall)); yield return true;
            Tap(new(854, 625)); yield return true;
            Require(Game.CurrentRecord == 0 && PlayingVillageAsset == "VillageBgm206", "6011 restores original daytime background");
            Key(KeyCode.Escape); yield return true;
            testTime = testTime.AddHours(9); base.OnUpdate(TimeSpan.FromMilliseconds(20));
            Require(PlayingVillageAsset == "VillageBgm196", "native 19:00 night default");
            Console.WriteLine("D3D11 relaunch, saved BGM_002, island day/night 134/136, return to chosen record, default reset and manor day/night 206/196 passed.");
            yield break;
        }
        Require(PlayingVillageAsset == "VillageBgm206", "default day track before any purchase");
        void EndTrack(string current)
        {
            using var track = Resources.Get<MusicTrack>(new("mole", current)).Load();
            Require(track.Value.Duration > TimeSpan.Zero, $"decoded duration of {current}");
            base.OnUpdate(track.Value.Duration + TimeSpan.FromSeconds(1));
        }
        EndTrack("VillageBgm206");
        Require(PlayingVillageAsset == "ManorAmbience207", "daytime environment follows the score");
        for (int i = 0; i < 4; i++) EndTrack("ManorAmbience207");
        Require(PlayingVillageAsset == "VillageBgm206", "the original game resumes the score on the fifth call");
        testTime = testTime.AddHours(9);
        base.OnUpdate(TimeSpan.FromMilliseconds(20));
        EndTrack("VillageBgm196");
        Require(PlayingVillageAsset == "ManorAmbience198", "the night environment follows the night score");
        testTime = testTime.AddHours(-9);
        base.OnUpdate(TimeSpan.FromMilliseconds(20));
        Console.WriteLine("Manor day and night ambience 207/198 played, with the daytime score restored after four ambient tracks.");
        Tap(ToScreen(hall)); yield return true;
        Capture("building");
        Tap(new(854, 695)); yield return true;
        Require(InMusicHall, "actual 6011 change-music control");
        Capture("records");
        Tap(new(920, 191)); yield return true;
        Capture("shell-confirm");
        Tap(new(610, 459)); yield return true;
        Require(Game.BonusCurrency == 10 && !Game.OwnsRecord(1) && PlayingVillageAsset == "VillageBgm206",
            $"cancel preserves playback and wallet (coins={Game.Coins}, shells={Game.BonusCurrency}, owns={Game.OwnsRecord(1)}, track={PlayingVillageAsset})");
        Tap(new(920, 191)); Tap(new(448, 459)); yield return true;
        Require(Game.BonusCurrency == 0 && Game.OwnsRecord(1) && PlayingVillageAsset == "ManorTheme", "ten shells start BGM 001");
        Tap(new(920, 382)); yield return true; Capture("coin-confirm");
        Tap(new(448, 459)); yield return true;
        Require(Game.Coins == 0 && Game.OwnsRecord(2) && PlayingVillageAsset == "MusicHall_BGM_002", "coin purchase starts BGM 002");
        Capture("playing");
        Tap(new(920, 191)); yield return true;
        Require(Game.CurrentRecord == 1 && Game.BonusCurrency == 0 && PlayingVillageAsset == "ManorTheme", "replay an owned record directly");
        Tap(new(920, 382)); yield return true;
        Require(Game.Coins == 0 && Game.CurrentRecord == 2, "no charge to reselect BGM 002");
        Key(KeyCode.Down); Key(KeyCode.Down); yield return true;
        Capture("last-record"); Key(KeyCode.Return); yield return true;
        Capture("insufficient"); Key(KeyCode.Escape); yield return true;
        Require(!Game.OwnsRecord(4) && PlayingVillageAsset == "MusicHall_BGM_002", "unaffordable track does not interrupt the current track");
        Require(Game.BeginCutFruit() && Game.CompleteCutFruit(1, 0, 20000, 0), "earn the remaining test coins");
        Key(KeyCode.Return); Key(KeyCode.Return); yield return true;
        Require(Game.CurrentRecord == 4 && PlayingVillageAsset == "MusicHall_BGM_005", "fourth record plays after confirmation");
        Key(KeyCode.Up); Key(KeyCode.Return); Key(KeyCode.Return); yield return true;
        Require(Game.CurrentRecord == 3 && PlayingVillageAsset == "MusicHall_BGM_004", "third record plays after confirmation");
        Key(KeyCode.Up); Key(KeyCode.Return); yield return true;
        Require(Game.CurrentRecord == 2 && Game.Coins == 0, "all four tracks selected through the visible list");
        Tap(new(300, 270)); yield return true;
        Require(InManor && PlayingVillageAsset == "MusicHall_BGM_002", "tap outside the original panel returns to the manor");
        Key((KeyCode)'M'); Require(PlayingVillageAsset == null, "mute the selected record");
        Key((KeyCode)'M'); Require(PlayingVillageAsset == "MusicHall_BGM_002", "unmute the same record");
        Require(FarmGame.TryLoad(Game.Map, Storage!.UserData.Read("manor/home.bin")!, CurrentTime, out var saved) &&
            saved.CurrentRecord == 2 && saved.OwnsRecord(1) && saved.Coins == 0, "wallet, ownership and selection committed together");
        Console.WriteLine("D3D11 6011, four original record rows, two purchase currencies, direct playback, mute, close and save passed.");
    }
}
