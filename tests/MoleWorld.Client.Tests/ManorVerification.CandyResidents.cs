using WindEngine.Input;
using System.Reflection;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? CandyResidentSession { get; init; }

    private IEnumerable<bool> VerifyCandyResidents(bool restart)
    {
        Tile house = new(94, 9);
        testTime = new(2026, 1, 8, 8, 0, 0, TimeSpan.FromHours(8));
        string checkpoint = Path.Combine(runRoot, "eaten-candies.txt");
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        long[] saved = restart ? File.ReadAllLines(checkpoint).Select(long.Parse).ToArray() : [];
        if (restart) testTime = DateTimeOffset.FromUnixTimeMilliseconds(saved[5] - 1000);
        else
        {
            PrepareResidentCampaign();
            var farm = FarmGame.CreateEstate(scene.Map, testTime, [new(house, FarmGame.CandyHouseId, 0, 4, 0)]);
            Require(farm.BeginFishing() && farm.CompleteFishing(1, 1000000) && farm.EnterCandyHouse() &&
                farm.MixCandy([1101, 1102]) == 1201, "prepare a working kitchen with its first guaranteed penguin candy");
            // Include one hamburger from a previous mix. This scenario starts at the stocked shelf.
            var stock = (Dictionary<int, int>)typeof(FarmGame).GetField("candies", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(farm)!;
            stock[1207] = 1;
            farm.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) farm.ReadAchievement(medal.Id);
            Storage.UserData.Write("manor/home.bin", farm.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        }
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.GetStructureId(house) == FarmGame.CandyHouseId, "open the estate with the physical candy house");
        Vector2 ScreenFoot(Vector2 world) => world - scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
        void TickCandy(double seconds)
        {
            testTime = testTime.AddSeconds(seconds);
            base.OnUpdate(TimeSpan.FromSeconds(seconds));
        }

        if (restart)
        {
            Require(Game.Coins == saved[0] && Game.BonusCurrency == saved[1] && Game.Experience == saved[2] &&
                Game.AvailableResidentCount == saved[3] - 2 && Game.CandyCount(1201) == 0 && Game.CandyCount(1207) == 0 &&
                Game.CandyForms.Count == 2, "reopening does not refund candy, release workers early or repeat XP");
            Require(Game.CandyForms.Any(f => f.Key == saved[4] && f.Id == 1301 && f.EndsAt == saved[5] && f.Position == new Tile((int)saved[8], (int)saved[9])) &&
                Game.CandyForms.Any(f => f.Key == saved[6] && f.Id == 1303 && f.EndsAt == saved[7] && f.Position == new Tile((int)saved[10], (int)saved[11])),
                "both identities, walked tiles and separate original expiration timestamps survive a new process");
            Capture("two-transformations-reloaded");
            foreach (long expires in new[] { saved[5], saved[7] })
            {
                testTime = DateTimeOffset.FromUnixTimeMilliseconds(expires);
                base.OnUpdate(TimeSpan.FromMilliseconds(20));
                yield return true;
                int left = expires == saved[5] ? 1 : 0;
                Require(Game.CandyForms.Count == left && Game.AvailableResidentCount == saved[3] - left &&
                    Game.Experience == saved[2] && Game.Coins == saved[0] && Game.BonusCurrency == saved[1],
                    "at its six-hour deadline each transformation returns exactly one worker and gives no reward");
            }
            for (int i = 0; i < 8; i++) { TickCandy(.125); yield return true; }
            Require(!CandyResidents.Any(c => c.Action is 1301 or 1303) && Game.AvailableResidentCount == saved[3] &&
                Game.Experience == saved[2] && ReadIslandEstate().CandyForms.Count == 0, "the map and saved roster return to ordinary residents");
            Capture("workers-restored");
            Console.WriteLine($"Cold restart: penguin #{saved[4]} and hamburger #{saved[6]} both present one second before the first deadline. Workers {saved[3]-2} -> {saved[3]-1} -> {saved[3]}, same {Game.Experience} XP, {Game.Coins} beans and {Game.BonusCurrency} shells.");
            yield break;
        }

        int beans = Game.Coins, shells = Game.BonusCurrency, initialXp = Game.Experience, workers = Game.AvailableResidentCount;
        int fed = 0;
        foreach (var (sweet, form, name, site) in new[] { (1201, 1301, "penguin", new Tile(95,18)), (1207, 1303, "hamburger", new Tile(92,22)) })
        {
            Tap(ToScreen(house)); yield return true;
            Require(!InManor && Game.CandyCount(sweet) == 1 && !Game.IsWalkBlocked(site), $"open stocked kitchen to feed {name}");
            if (fed == 0) Capture("candy-shelf");
            Tap(new(915, 187)); // the first remaining row, after the penguin is removed
            Require(InManor && Game.CandyCount(sweet) == 1, "choosing a candy has not yet spent it");
            Tap(ToScreen(site)); yield return true;
            Require(Game.CandyCount(sweet) == 1 && !Game.CandyDrops.ContainsKey(site) &&
                Game.AvailableResidentCount == workers - fed && Game.Experience == initialXp + fed * 1000,
                "moving the mode-9 preview neither spends the candy nor dispatches a resident");
            var accept = EditToolRect(0);
            MatchScreenArt(Capture(name + "-preview"), "EditConfirm", accept.X, accept.Y, 8);
            Tap(new(accept.X + accept.Width / 2, accept.Y + accept.Height / 2)); yield return true;
            Require(Game.CandyCount(sweet) == 0 && Game.CandyDrops.TryGetValue(site, out var drop) && drop.Id == sweet &&
                Game.AvailableResidentCount == workers - fed - 1 && Game.Experience == initialXp + fed * 1000,
                "one physical drop debits one candy and reserves a resident without paying XP");
            var groundArt = art.Catalog.World(sweet) ?? throw new InvalidDataException("The candy has no original world sprite.");
            Vector2 placedAt = ToScreen(site);
            MatchScreenArt(Capture(name + "-dropped"), groundArt.Id,
                (int)MathF.Round(placedAt.X - groundArt.Source.Width / 2f),
                (int)MathF.Round(placedAt.Y - groundArt.Source.Height), 8, groundArt.Source);
            var order = Game.CandyDrops[site];
            long eats = order.EatsAt;
            Require(eats - order.StartsEatingAt == 4292, "the original 103 ticks of eating precede the XP");
            var travel = new List<Vector2>();
            bool sawEat = false, sawClocks = false;
            while (testTime.ToUnixTimeMilliseconds() < eats)
            {
                var actor = CandyResidents.FirstOrDefault(c => c.CandyId == sweet);
                if (actor.CandyId == sweet && actor.Action is >= 0 and <= 7)
                    travel.Add(actor.Position);
                long unix = testTime.ToUnixTimeMilliseconds();
                // At dispatch the resident can still be outside the camera. Sample both clocks on the way in.
                long sample = order.DroppedAt + (order.StartsEatingAt - order.DroppedAt) * 7 / 10;
                if (!sawClocks && actor.CandyId == sweet && unix >= sample && unix < order.StartsEatingAt)
                {
                    int[] routeFrame = Capture(name + "-dispatch-clocks");
                    double age = (unix - order.DroppedAt - FarmGame.CandyCallMilliseconds) / 1000d;
                    MatchCandyClock(art, routeFrame, placedAt - new Vector2(0,groundArt.Source.Height), age, false);
                    MatchCandyClock(art, routeFrame, ScreenFoot(actor.Position) + new Vector2(20,-96), age, true);
                    sawClocks = true;
                }
                if (actor.Action == 8 && !sawEat)
                {
                    var frame = Capture(name + "-eating");
                    RequireGroundCandyGone(art, frame, placedAt, groundArt);
                    MatchActorFrame(art, frame, ScreenFoot(actor.Position), "Actor_mole_data", "Actor_mole", [8]);
                    sawEat = true;
                }
                Require(Game.Experience == initialXp + fed * 1000, "approaching and chewing do not pay early");
                TickCandy(.125);
                yield return true;
            }
            float approach = travel.Count < 2 ? 0 : Vector2.Distance(travel[0], travel[^1]);
            Require(sawEat && (sawClocks && approach >= 6 || fed > 0 && order.Route.Count == 1),
                $"the assigned resident reaches {name} over its {order.Route.Count}-tile route ({approach:F1}px) and plays action 8");
            bool smoke = false;
            for (int i = 0; i < 32 && !CandyResidents.Any(c => c.Action == form); i++)
            {
                if (!smoke && CandyResidents.Any(c => c.CandyId == sweet && c.Action == -1))
                {
                    Require(Game.Experience == initialXp + (fed + 1) * 1000, "the meal has paid once before the transformation smoke clears");
                    Capture(name + "-smoke");
                    smoke = true;
                }
                TickCandy(.125);
                yield return true;
            }
            Require(smoke, "the original transformation smoke follows the eating animation");
            var transformed = Game.CandyForms.Single(f => f.Id == form);
            fed++;
            Require(transformed.EndsAt - transformed.StartedAt == 21600000 && Game.Experience == initialXp + fed * 1000 &&
                Game.Coins == beans && Game.BonusCurrency == shells, "one candy pays its 1,000 XP once and creates a six-hour form");
            var original = CandyResidents.Single(c => c.Action == form);
            Require(original.Key == transformed.Key, "the visible form belongs to the saved identity");
            for (int i = 0; i < 160 && (Game.CandyForms.Single(f => f.Id == form).Position == transformed.Site ||
                Vector2.Distance(original.Position, CandyResidents.Single(c => c.Key == original.Key && c.Action == form).Position) < 12); i++)
            { TickCandy(.125); yield return true; }
            var walking = CandyResidents.Single(c => c.Action == form);
            Require(Vector2.Distance(original.Position, walking.Position) >= 12, "the transformed animal moves away from its spawning position");
            var foot = ScreenFoot(walking.Position);
            MatchActorFrame(art, Capture(name + "-walking"), foot, "CandyResidentMotion", "CandyResidentSheet", form == 1301 ? [0] : [2, 3]);
            Tap(foot - new Vector2(0, 20)); yield return true;
            Require(InCandyResidentInfo && Game.Experience == initialXp + fed * 1000, "tap the walking animal to open its own information card without another award");
            int[] info = Capture(name + "-info");
            MatchScreenArt(info, "FieldClose", 945, 10, 8);
            Tap(new(979,44)); yield return true;
            Require(InManor && !InCandyResidentInfo && Game.CandyForms.Count == fed, "closing the animal card returns to the same two-step transaction");
            Console.WriteLine($"{name}: shelf {sweet} -> 0, approach moved {approach:F1}px, action 8 played before award, original form {form} #{transformed.Key} walked {Vector2.Distance(original.Position,walking.Position):F1}px. XP {initialXp + (fed-1)*1000} -> {Game.Experience}; {beans} beans, {shells} shells.");
        }
        var penguin = Game.CandyForms.Single(f => f.Id == 1301);
        var hamburger = Game.CandyForms.Single(f => f.Id == 1303);
        File.WriteAllLines(checkpoint, new long[] { beans, shells, Game.Experience, workers, penguin.Key, penguin.EndsAt,
            hamburger.Key, hamburger.EndsAt, penguin.Position.X, penguin.Position.Y, hamburger.Position.X, hamburger.Position.Y }.Select(v => v.ToString()));
    }

    private void RequireGroundCandyGone(ManorContent art, int[] screen, Vector2 foot, ArtRegion ground)
    {
        var atlas = art.Picture(ground.Id);
        var pixels = new int[atlas.Width * atlas.Height];
        Render.GraphicsDriver.GetImageData(atlas,pixels);
        int left = (int)MathF.Round(foot.X - ground.Source.Width * .5f), top = (int)MathF.Round(foot.Y - ground.Source.Height);
        int solid = 0, same = 0;
        for (int y = 0; y < ground.Source.Height; y++)
        for (int x = 0; x < ground.Source.Width; x++)
        {
            int original = pixels[(ground.Source.Y+y)*atlas.Width+ground.Source.X+x];
            if ((uint)original >> 24 != 255) continue;
            solid++;
            if (screen[(top+y)*Width+left+x] == original) same++;
        }
        Require(solid > 100 && same < solid * .1, $"ground candy disappears when chewing begins: {same}/{solid} unchanged pixels");
    }

    private void MatchCandyClock(ManorContent art, int[] screen, Vector2 bottom, double age, bool worker)
    {
        float scale = worker ? .8f : 1f;
        double period = worker ? .4 : .5;
        if (worker) bottom.Y -= (float)(3 * (1 - Math.Abs(age / period % 2 - 1)));
        MatchDispatchClock(art, screen, bottom, age, period, scale, worker ? "Worker" : "Candy");
    }

    private void MatchDispatchClock(ManorContent art, int[] screen, Vector2 bottom, double age,
        double period, float scale, string label)
    {
        const int extent = 32;
        var center = bottom - new Vector2(0, 12 * scale);
        int left = (int)MathF.Floor(center.X) - extent / 2, top = (int)MathF.Floor(center.Y) - extent / 2;
        using var target = Render.GraphicsDriver.CreateRenderTarget(extent, extent);
        var g = Render.CreateGraphics(target);
        var matrix = Transform2D.Identity;
        matrix.Scale(scale, scale);
        var region = new Rect(0,0,24,24);
        g.DrawImageMatrix(art.Picture("WorkerAlarmFace"), ref matrix, region, center.X-left, center.Y-top);
        matrix.RotateRad((float)(-Math.Tau * (age % period) / period));
        g.DrawImageMatrix(art.Picture("WorkerAlarmHand"), ref matrix, region, center.X-left, center.Y-top);
        int[] expected = new int[extent*extent];
        Render.GraphicsDriver.GetImageData(target,expected);
        int solid = 0, matches = 0;
        for (int y = 0; y < extent; y++)
        for (int x = 0; x < extent; x++)
        {
            int pixel = expected[y*extent+x];
            if ((uint)pixel >> 24 != 255) continue;
            solid++;
            int actual = screen[(top+y)*Width+left+x];
            if (Math.Abs((pixel & 255) - (actual & 255)) <= 6 &&
                Math.Abs(((pixel >> 8) & 255) - ((actual >> 8) & 255)) <= 6 &&
                Math.Abs(((pixel >> 16) & 255) - ((actual >> 16) & 255)) <= 6) matches++;
        }
        Require(solid > 70 && matches >= solid * .82, $"{label} dispatch clock: {matches}/{solid} original pixels");
        Console.WriteLine($"{label} dispatch clock: {matches}/{solid} original pixels.");
    }

    private void MatchActorFrame(ManorContent art, int[] screen, Vector2 foot, string data, string texture, int[] actions,
        IReadOnlySet<int>? foregroundPixels = null, float scale = 1, bool moduleBottomLeft = false)
    {
        using var bytes = new MemoryStream(art.Data(data));
        using var layout = JsonDocument.Parse(bytes);
        bytes.Position = 0;
        var sheet = ASpriteSheet.Load(bytes, art.Picture(texture));
        int tickRate = layout.RootElement.GetProperty("tickRate").GetInt32();
        int left = (int)MathF.Floor(foot.X) - 65, top = (int)MathF.Floor(foot.Y) - 100;
        const int width = 130, height = 136;
        // Yali can walk near the bottom edge after consecutive simulation ticks without a draw.
        // Shift the sample's empty margin rather than reading outside the frame.
        Require(left >= 0 && top >= 0 && left + width <= Width && foot.Y < Height, "actor is visible on screen");
        top = Math.Min(top, Height - height);
        var pixels = new int[width * height];
        float best = 0;
        foreach (int action in actions)
        {
            int at = 0;
            foreach (var key in layout.RootElement.GetProperty("actions")[action].EnumerateArray())
            {
                foreach (bool mirror in moduleBottomLeft ? new[] { false } : new[] { false, true })
                {
                    using var target = Render.GraphicsDriver.CreateRenderTarget(width,height);
                    var graphics = Render.CreateGraphics(target);
                    if (moduleBottomLeft)
                        sheet.DrawFromModuleBottomLeft(graphics, action, (at + .01) / tickRate, foot.X-left, foot.Y-top, scale);
                    else sheet.Draw(graphics, action, (at + .01) / tickRate, foot.X-left, foot.Y-top, scale, mirror);
                    Render.GraphicsDriver.GetImageData(target, pixels);
                    int matches = 0, solid = 0;
                    for (int y = 0; y < height; y += 2)
                    for (int x = 0; x < width; x += 2)
                    {
                        int expected = pixels[y*width+x];
                        int position = (top+y)*Width+left+x;
                        if ((uint)expected >> 24 != 255 || foregroundPixels?.Contains(position) == true) continue;
                        solid++;
                        if (expected == screen[position]) matches++;
                    }
                    if (solid < 80) continue;
                    best = Math.Max(best, (float)matches / solid);
                    if (best >= .85f) { Console.WriteLine($"{texture} action {action}: {matches}/{solid} original opaque samples."); return; }
                }
                at += key[1].GetInt32();
            }
        }
        throw new InvalidOperationException($"{texture} at {foot} did not match its original animation (best {best:P1}).");
    }
}
