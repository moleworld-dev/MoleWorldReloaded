using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? CinemaSession { get; init; }
    private bool frameClockPaused;

    protected override void OnUpdate(TimeSpan elapsed) => base.OnUpdate(frameClockPaused ? TimeSpan.Zero : elapsed);

    private IEnumerable<bool> VerifyCinema()
    {
        const int id = FarmGame.OpenAirCinemaId;
        bool reload = CinemaSession == "cinema-reload";
        testTime = new DateTimeOffset(2026, 1, 1, 4, 0, 0, TimeSpan.Zero);
        using var art = new ManorContent(Resources);
        if (!reload)
        {
            var home = ManorScene.Load(art.Data("Manor_home"));
            var state = FarmGame.CreateEstate(home.Map, testTime, home.InitialObjects.Select(o => o with { Crop = 0 }));
            int xp = 0;
            while (ManorCatalog.Default.LevelAt(xp) < 18) xp += 100;
            SetFixtureBalance(state, experience: xp, shells: 100);
            Storage!.UserData.Write("manor/home.bin", state.Save());
        }

        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.Level == 18, "daylight level-18 estate");
        var baseArt = art.Catalog.World(id)!.Value.Source;
        Require(baseArt.Width == 360 && baseArt.Height == 257, "original 14146 body dimensions");
        Tile site;
        if (!reload)
        {
            int shells = Game.BonusCurrency;
            Key((KeyCode)'B'); yield return true;
            SelectStoreItem(id); yield return true;
            Capture("cinema-shop");
            Tap(new(266, 683)); yield return true;
            Require(InManor && Game.SelectedConstructionId == id, "14146 selected through the shop");
            byte[] saved = Game.Save();
            var candidates = from x in Enumerable.Range(0, Game.Map.Width)
                             from y in Enumerable.Range(0, Game.Map.Height)
                             let t = new Tile(x, y) let p = ToScreen(t)
                             where !Game.Map.IsPlot(t) && p.X > 440 && p.X < 765 && p.Y > 370 && p.Y < 595
                             orderby Vector2.DistanceSquared(p, new Vector2(630, 485))
                             select t;
            site = candidates.First(t =>
            {
                if (!FarmGame.TryLoad(Game.Map, saved, testTime, out var preview) ||
                    !preview.PlaceConstruction(t, testTime)) return false;
                preview.Update(120, testTime);
                return preview.GetStructureId(t) == id;
            });
            PlaceOnMap(site);
            for (int i = 0; i < 100 && Game.GetLand(site) != LandStage.Ready; i++)
                base.OnUpdate(TimeSpan.FromSeconds(.2));
            Require(Game.GetStructureId(site) == id && Game.BonusCurrency == shells - 60,
                $"bought and placed cinema at {site} for 60 shells: {Game.Status}, {Game.BonusCurrency}");
        }
        else site = Game.FreeSites.Single(site => Game.GetStructureId(site) == id);

        Vector2 Foot() => ToScreen(site) + new Vector2(0, 15);
        Vector2 Picture(int x, int y)
        {
            bool mirror = Game.IsFlipped(site);
            return new(MathF.Round(Foot().X - baseArt.Width * (mirror ? 6f/11f : 5f/11f)) + (mirror ? baseArt.Width-x : x),
                MathF.Round(Foot().Y - baseArt.Height) + baseArt.Height - y);
        }
        void MatchFilm(string name, int frame)
        {
            Vector2 center = Picture(220,166);
            var pixels = Capture(name);
            if (Game.IsFlipped(site))
                for (int y = 0; y < 116; y++)
                    Array.Reverse(pixels, ((int)center.Y - 58 + y) * Width + (int)center.X - 54, 108);
            MatchScreenArt(pixels, "CinemaReels", (int)center.X - 54, (int)center.Y - 58, 6,
                new Rect((frame - 1) * 108, 0, 108,116));
        }
        void FinishWalk()
        {
            base.OnUpdate(TimeSpan.FromSeconds(.2));
        }

        yield return true;
        MatchFilm(reload ? "cinema-reloaded" : "cinema-start", 3);
        int coins = Game.Coins, experience = Game.Experience;
        if (reload)
        {
            Require(Game.GetProduction(site, CurrentTime)?.RemainingSeconds == 86400, "paid reward cooldown restored in next process");
            testTime = testTime.AddSeconds(86399);
            Require(Game.GetProduction(site, CurrentTime)?.RemainingSeconds == 1, "last second is ineligible");
            Tap(Picture(220,166)); FinishWalk(); yield return true;
            Require(Game.Coins == coins && Game.Experience == experience, "early screen tap changes only the film");
            MatchFilm("cinema-last-second", 4);
            testTime = testTime.AddSeconds(1);
            yield return true;
            Tap(Picture(220,166)); FinishWalk(); yield return true;
            MatchFilm("cinema-second-collection", 5);
            var layout = Game.Save();
            var destinations = from x in Enumerable.Range(0, Game.Map.Width)
                               from y in Enumerable.Range(0, Game.Map.Height)
                               let t = new Tile(x,y) let p = ToScreen(t)
                               where t != site && !Game.Map.IsPlot(t) && p.X is > 425 and < 760 && p.Y is > 365 and < 630
                               orderby Vector2.DistanceSquared(p,ToScreen(site))
                               select t;
            var moved = destinations.First(t => FarmGame.TryLoad(Game.Map,layout,testTime,out var copy) &&
                copy.EditStructure(site,t,true,testTime));
            Key((KeyCode)'E');
            Tap(ToScreen(site));
            Require(EditingObject, "select placed cinema in edit mode");
            TapEditTool(1);
            DragBuilding(site,moved);
            TapEditTool(0);
            Key(KeyCode.Escape);
            yield return true;
            site = moved;
            Require(Game.IsFlipped(site), "confirmed mirrored cinema");
            MatchFilm("cinema-mirrored",5);
            Tap(Picture(220,166)); yield return true;
            MatchFilm("cinema-mirrored-next",6);
            Console.WriteLine("Reload began on frame 3. At +86399s film selected 4 without payment; at +86400s film selected 5 with payment. Mirrored art matched frames 5 and 6 at the native flipped anchor.");
        }
        else
        {
            Require(Game.GetProduction(site, CurrentTime) is { RemainingSeconds: 0, Coins: 37, Experience: 70 },
                "level-18 membership tier 3 truncates 35 and 65 times 1.08");
            Tap(Foot() + new Vector2(0, -baseArt.Height - 19));
            FinishWalk(); yield return true;
            MatchFilm("cinema-flag-collection", 3);
            // The reward floats across the projector and must finish before comparing lamp frames.
            base.OnUpdate(TimeSpan.FromSeconds(3.1));
            yield return true;
            frameClockPaused = true;
            int[] Lamp(string name)
            {
                Vector2 lamp = Picture(134,125);
                int[] pixels = Capture(name), result = new int[61 * 63];
                for (int row = 0; row < 63; row++)
                    Array.Copy(pixels, ((int)lamp.Y - 34 + row) * Width + (int)lamp.X - 38, result, row * 61,61);
                return result;
            }
            static int Difference(int[] a, int[] b) => a.Where((p,i) => p != b[i]).Count();
            int[] idle = Lamp("cinema-lamp-idle");
            Tap(Picture(220,166)); yield return true;
            int first = Difference(idle,Lamp("cinema-lamp-flash"));
            base.OnUpdate(TimeSpan.FromSeconds(.045)); yield return true;
            int[] softer = Lamp("cinema-lamp-second");
            base.OnUpdate(TimeSpan.FromSeconds(1d/24)); yield return true;
            int repeat = Difference(softer,Lamp("cinema-lamp-repeat"));
            base.OnUpdate(TimeSpan.FromSeconds(.09)); yield return true;
            int finished = Difference(idle,Lamp("cinema-lamp-finished"));
            Require(first > 30 && repeat > 30 && finished < 10,
                $"projector begins and repeats its two-frame flash, then settles: {first}, {repeat}, {finished} pixels");
            Console.WriteLine($"Projector source effects: {first} changed pixels on touch, {repeat} across the repeated frames, {finished} after settling.");
            frameClockPaused = false;
            MatchFilm("cinema-film-4",4);
            foreach (int frame in new[] {5,6,7,3,4})
            {
                Tap(Picture(220,166)); yield return true;
                MatchFilm("cinema-film-" + frame, frame);
            }
        }
        Require(Game.Coins == coins + 37 && Game.Experience == experience + 70 &&
            Game.GetProduction(site, CurrentTime)?.RemainingSeconds == 86400, "exactly one payout per period");
        base.OnUpdate(TimeSpan.FromSeconds(.2));
        Console.WriteLine($"D3D11 {CinemaSession} at {site}, membership 3, coins {coins}->{Game.Coins}, " +
            $"XP {experience}->{Game.Experience}, next collection in 86400 seconds.");
    }
}
