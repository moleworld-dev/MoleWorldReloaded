using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? IslandMedalSession { get; init; }

    private IEnumerable<bool> VerifyIslandMedals(bool reload)
    {
        using var art = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(art.Data("GoldenIslandMap"),IslandJson.Default.IslandMap)!;
        var catalog = map.Economy.Achievements!.OrderBy(x=>x.Type).ToArray();

        IslandSave Read() => ReadAccountIsland();
        if (!reload)
        {
            PrepareResidentCampaign();
            var home = ManorScene.Load(art.Data("Manor_home"));
            var farm = FarmGame.CreateEstate(home.Map,CurrentTime,home.InitialObjects);
            int needed=Enumerable.Range(0,1_000_000).First(x=>ManorCatalog.Default.LevelAt(x)==18);
            Require(farm.BeginFishing() && farm.CompleteFishing(1,needed),"level-18 mainland fixture");
            Storage!.UserData.Write("manor/home.bin",farm.Save());
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        Key((KeyCode)'T'); Tap(new(96,433)); Tap(new(447,464));
        if (!reload) FinishIslandStory(1);
        Require(!InIslandStory,"island album can be used after the introductory dialogue");
        for(int i=0;i<42;i++) base.OnUpdate(TimeSpan.FromSeconds(1.0/60));
        yield return true;
        if (!reload)
        {
            Capture("island-medal-notice");
            Tap(new(100,280));
            Require(InIslandMedals && SelectedIslandMedal==1,"new island badge opens its own row");
        }
        else Tap(new(315,40));
        Require(InIslandMedals,"original island HUD ribbon opens collection");
        yield return true;
        var screen=Capture(reload?"island-medals-reopened":"island-medals-first");
        using var frames=JsonDocument.Parse(art.Data("IslandMedalFrames"));
        var frame=frames.RootElement.GetProperty("achievement_badge_hv_1");
        Rect source=new(frame[0].GetInt32(),frame[1].GetInt32(),frame[2].GetInt32(),frame[3].GetInt32());
        MatchScreenArt(screen,"IslandMedalAtlas",121,123+(150-source.Height)/2,8,source);
        frame=frames.RootElement.GetProperty("star");
        source=new(frame[0].GetInt32(),frame[1].GetInt32(),frame[2].GetInt32(),frame[3].GetInt32());
        MatchScreenArt(screen,"IslandMedalAtlas",772,233+(22-source.Height)/2,8,source);
        var saved=Read();
        Require(catalog.Length==29 && saved.MedalDates.Keys.Order().SequenceEqual([1,24,25,26]) && !saved.NewMedals.Contains(1),
            "separate island ledger and once-shown first badge");
        string receipt=Path.Combine(runRoot,"island-medal-balances.txt");
        var account=new[]{saved.Coins.ToString(),saved.Experience.ToString(),saved.Potatoes.ToString(),saved.Popularity.ToString(),
            saved.MedalDates[1].ToString()};
        if (reload) Require(File.ReadAllLines(receipt).SequenceEqual(account),"reopening persisted dates and all four reward balances");
        else File.WriteAllLines(receipt,account);
        if (!reload)
        {
            var scale = Render.ScreenScales;
            InputPoint At(int y) => new(scale.TransX + 500 * scale.ScaleRatioX, scale.TransY + y * scale.ScaleRatioY);
            Input.Dispatch(InputEvent.Touch(new(5, At(560), default, true, InputTouchState.Pressed)));
            Input.Dispatch(InputEvent.Touch(new(5, At(410), default, true, InputTouchState.Moved)));
            Input.Dispatch(InputEvent.Touch(new(5, At(410), default, true, InputTouchState.Released)));
            yield return true;
            Require(!SameAlbumRows(screen, Capture("island-medals-touch")), "touch scrolls one island card");
            Input.Dispatch(InputEvent.Mouse(new(At(410), InputButtonState.Released, InputButtonState.Released, 0)));
            Input.Dispatch(InputEvent.Mouse(new(At(410), InputButtonState.Released, InputButtonState.Released, 120)));
            yield return true;
            Require(SameAlbumRows(screen, Capture("island-medals-wheel")), "one wheel notch returns to the same first 3.75 cards");
        }
        for (int i=0;i<9;i++) Key(KeyCode.Next);
        Tap(new(165,610));
        Require(SelectedIslandMedal==catalog[^1].Id,"scroll through all 29 awards in source type order");
        yield return true;
        Capture("island-medals-last");
        Tap(new(976,40));
        Require(!InIslandMedals,"original close returns to island");
        if (!reload)
        {
            for (int i=0;i<300;i++) base.OnUpdate(TimeSpan.FromSeconds(1.0/60));
            Tap(new(100,280));
            Require(InIslandMedals && SelectedIslandMedal==24,"queued VIP badge targets its original island row");
            yield return true;
            Capture("island-medals-vip");
            Key(KeyCode.Escape);
        }
        Tap(new(79,717));
        Require(InManor,"leave the island after using medals");
        Tap(new(315,40)); yield return true;
        Require(!InManor && !InIslandMedals, "mainland ribbon opens its separate collection");
        Capture("mainland-medals-after-island");
        Console.WriteLine($"Island medals: {catalog.Length} original items, four balances preserved, mainland album reachable.");
    }
}
