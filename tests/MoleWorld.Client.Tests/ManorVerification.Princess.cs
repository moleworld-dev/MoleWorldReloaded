using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? PrincessSession { get; init; }

    private IEnumerable<bool> VerifyPrincess()
    {
        using var art = new ManorContent(Resources);
        var home = ManorScene.Load(art.Data("Manor_home"));
        if (PrincessSession == "princess-reload") testTime = testTime.AddHours(7);
        else
        {
            // Fund the villa and optional recruits. Every building still goes through the normal shop path.
            var fixture = FarmGame.CreateEstate(home.Map, testTime, home.InitialObjects.Select(o => o with { Crop = 0 }));
            SetFixtureBalance(fixture, experience: 4_000_000, shells: 100);
            Storage!.UserData.Write("manor/home.bin", fixture.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
            PrepareResidentCampaign();
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor, "home ready");
        if (PrincessSession == "princess-reload")
        {
            Require(PrincessScreenPosition.HasValue && Game.PrincessGiftRemaining(CurrentTime) == 18000 &&
                Game.EventAccepted(ManorEvent.Club) && Game.CurrentEventQuest(ManorEvent.Club)?.Id == 1,
                "the villa, five remaining hours and the accepted club commission survive a cold load");
            Console.WriteLine("Cold load restored the princess, 18,000 seconds remaining and the accepted first club commission.");
            Capture("princess-reopened");
            yield break;
        }
        Require(!Game.PrincessInManor && !PrincessScreenPosition.HasValue, "princess absent before villa");
        int shells = Game.BonusCurrency;
        Key((KeyCode)'B'); yield return true;
        SelectStoreItem(FarmGame.PrincessVillaId); yield return true;
        Capture("princess-villa-shop");
        Tap(new(266, 683)); yield return true;
        Require(InManor && Game.SelectedConstructionId == FarmGame.PrincessVillaId, "select princess villa at store");
        Tile villaSite = (from x in Enumerable.Range(0, Game.Map.Width)
                    from y in Enumerable.Range(0, Game.Map.Height)
                    let site = new Tile(x, y)
                    where InMapView(ToScreen(site)) && Game.CanPreviewPlacement(null, site, FarmGame.PrincessVillaId, false, false)
                    orderby Vector2.DistanceSquared(ToScreen(site), new Vector2(512, 450))
                    select site).First();
        if (PreviewTile is {} initial && initial != villaSite) DragBuilding(initial, villaSite);
        Require(PreviewTile == villaSite, "the 4×4 villa preview is on clear land");
        TapEditTool(0);
        for (int i = 0; i < 15 && !PrincessScreenPosition.HasValue; i++) yield return true;
        Require(Game.BonusCurrency == shells - 50 && Game.PrincessGiftRemaining(testTime) == 21600 &&
            PrincessScreenPosition.HasValue, $"villa: shells {Game.BonusCurrency}, cooldown {Game.PrincessGiftRemaining(testTime)}, actor {PrincessScreenPosition}, {Game.Status}");
        testTime = testTime.AddHours(6);
        yield return true;
        Vector2 Camera() => home.Center(home.Map.Spawn) - ToScreen(home.Map.Spawn);
        var princessTile = home.Pick(PrincessScreenPosition!.Value + Camera());
        PanManorTo(princessTile, new(510, 415));
        yield return true;
        var xp = Game.Experience;
        var prompt = PrincessPromptPosition ?? throw new InvalidOperationException("Princess experience star missing");
        var star = art.Picture("HudExperience");
        int w = (int)MathF.Round(star.Width * .8f), h = (int)MathF.Round(star.Height * .8f);
        MatchMapArt(art, Capture("princess-gift-ready"), new("HudExperience", new(0, 0, star.Width, star.Height)),
            new((int)MathF.Round(prompt.X - w * .5f), (int)MathF.Round(prompt.Y - h * .5f), w, h), null, "princess XP star");
        int TouchForBlessing()
        {
            Vector2 foot = PrincessScreenPosition!.Value + Camera();
            float radius = Game.PrincessRadiusInTileWidths * home.TileWidth;
            int nearby = IdleResidentActors.Count(resident => Vector2.DistanceSquared(foot, resident.Position) < radius * radius);
            Tap(PrincessTouchPosition!.Value);
            return Math.Min(nearby, 6) * 25;
        }
        int expected = TouchForBlessing();
        yield return true;
        if (Game.Experience == xp)
        {
            Require(Game.Status.Contains("离么么公主太远") && Game.PrincessGiftRemaining(testTime) == 0, "no nearby residents");
            Capture("princess-no-residents");
            Key(KeyCode.Return);
            for (int i = 0; i < 8; i++) Require(Game.RecruitResident(), "recruit village residents");
            for (int i = 0; i < 120 && Game.Experience == xp; i++)
            {
                yield return true;
                expected = TouchForBlessing();
                if (Game.Experience == xp)
                {
                    Key(KeyCode.Return);
                    base.OnUpdate(TimeSpan.FromSeconds(.25));
                }
            }
            yield return true;
        }
        int award = Game.Experience - xp;
        Require(award > 0 && award == expected && Game.PrincessGiftRemaining(testTime) == 21600,
            $"map gift gave {award} XP for {expected / 25} nearby residents: {Game.Status}");
        Console.WriteLine($"Princess appeared near {princessTile}, blessed {expected / 25} nearby residents for {award} XP and restarted her six-hour cooldown.");
        Capture("princess-blessing");
        Tap(PrincessScreenPosition!.Value - new Vector2(0, 36));
        Require(Game.PrincessGiftRemaining(testTime) == 21600 && Game.Experience == xp + award, "cannot repeat the same award");
        base.OnUpdate(TimeSpan.FromSeconds(6));
        yield return true;
        var questFlag = PrincessPromptPosition ?? throw new InvalidOperationException("Princess commission marker missing");
        var flag = art.Picture("HudQuest");
        w = (int)MathF.Round(flag.Width * .8f);
        h = (int)MathF.Round(flag.Height * .8f);
        MatchMapArt(art, Capture("princess-club-mark"), new("HudQuest", new(0, 0, flag.Width, flag.Height)),
            new((int)MathF.Round(questFlag.X - w * .5f), (int)MathF.Round(questFlag.Y - h * .5f), w, h), null, "princess commission mark");
        Tap(PrincessTouchPosition!.Value);
        yield return true;
        Require(!InManor && !Game.EventAccepted(ManorEvent.Club), "the princess opens her first club assignment");
        MatchScreenArt(Capture("princess-club-commission"), "QuestConfirm", 832, 677, 8);
        Tap(new(893, 703));
        yield return true;
        Require(Game.EventAccepted(ManorEvent.Club) && Game.CurrentEventQuest(ManorEvent.Club)?.Id == 1 &&
            Game.Experience == xp + award, "accepting through the NPC keeps the blessing separate from the commission");
        Key(KeyCode.Escape);
    }
}
