using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? FieldWorkerSession { get; init; }

    private IEnumerable<bool> VerifyFieldWorkers(bool restart)
    {
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var seed = ManorCatalog.Default.FindItem(FarmGame.SpinachId)!;
        string checkpoint = Path.Combine(runRoot, "spinach-work.txt");
        long[] saved = restart ? File.ReadAllLines(checkpoint).Select(long.Parse).ToArray() : [];
        testTime = restart ? DateTimeOffset.FromUnixTimeMilliseconds(saved[4] + 6000) :
            new DateTimeOffset(2026, 1, 8, 12, 0, 0, TimeSpan.FromHours(8));
        if (!restart)
        {
            PrepareResidentCampaign();
            var objects = scene.InitialObjects.Select(o => o.Id == FarmGame.LandId ? o with { Crop = 0, AgeSeconds = 0 } : o);
            var estate = FarmGame.CreateEstate(scene.Map, testTime, objects);
            Tile original = scene.InitialObjects.Single(o => o.Id == FarmGame.LandId).Site;
            Require(new Tile[] { new(95,18), new(94,18), new(94,20), new(92,22) }.Any(t => estate.MoveStructure(original, t, testTime)),
                "place the starting field on a reachable site in the original estate");
            Storage.UserData.Write("manor/home.bin", estate.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
        }
        Tap(new(512,686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Tile bed = Game.FreeSites.Single(t => Game.GetStructureId(t) == FarmGame.LandId);
        Vector2 BedFoot() => ToScreen(bed) + new Vector2(0, scene.TileHeight * .5f);
        Vector2 ScreenFoot(Vector2 world) => world - scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
        void At(long unix)
        {
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(unix);
            base.OnUpdate(TimeSpan.FromMilliseconds(25));
        }
        void CheckCropFrame(string name, ArtRegion region, float? workerX = null)
        {
            Vector2 foot = BedFoot();
            var source = region.Source;
            int left = (int)MathF.Round(foot.X - source.Width * .5f);
            if (workerX.HasValue)
            {
                // The attendant can stand in front of the nearest row of sprouts.
                int skip = workerX < foot.X ? source.Width / 2 : 0;
                left += skip;
                source = new Rect(source.X + skip, source.Y, source.Width / 2, source.Height);
            }
            MatchScreenArt(Capture(name), region.Id, left, (int)MathF.Round(foot.Y - source.Height), 6, source);
        }

        if (!restart)
        {
            Require(InManor && Game.GetPlot(bed, CurrentTime) == CropStage.Empty, "enter the main estate and find its empty field");
            int workers = Game.AvailableResidentCount, xp = Game.Experience, beans = Game.Coins;
            int stock = Game.Spinach, harvested = Game.Harvested, shells = Game.BonusCurrency;
            int[] bare = ReadFrame();
            Tap(ToScreen(bed)); yield return true;
            Require(ChoosingSeed, "click the actual field to open the seed list");
            MatchScreenArt(Capture("01-seed-list"), "FieldCrops", 772, 11, 6);
            Tap(new(802,194)); yield return true;
            Require(InManor && Game.GetPlantId(bed) == seed.Id && Game.FieldWorkers.ContainsKey(bed),
                "select spinach in the original first seed row to place an order");
            var job = Game.FieldWorkers[bed];
            Require(job.PlantId == seed.Id && job.Route.Count > 1 && job.OrderedAt == CurrentTime.ToUnixTimeMilliseconds() &&
                job.ArrivesAt > job.DispatchedAt && job.GrowsAt == job.ArrivesAt && job.EndsAt - job.GrowsAt == 10000 &&
                Game.AvailableResidentCount == workers - 1 && Game.GetPlot(bed, CurrentTime) == CropStage.Planted,
                $"one resident gets the order and must walk before the ten-second clock starts (route {job.Route.Count}, {job})");
            var initial = FieldResidents.Single(r => r.Key == job.Key);
            At(job.DispatchedAt + (job.ArrivesAt-job.DispatchedAt) * 2 / 3); yield return true;
            var moving = FieldResidents.Single(r => r.Key == job.Key);
            float walked = Vector2.Distance(initial.Position, moving.Position);
            Require(moving.Action is 2 or 6 && walked > 8, "the assigned resident visibly approaches the field");
            MatchWaitingPreview(art, art.Catalog.Stage(seed.Id, "mature")!.Value, BedFoot(), bare, Capture("02-resident-approaching"));
            At(job.ArrivesAt - 1); yield return true;
            Require(Game.GetPlot(bed, CurrentTime) == CropStage.Planted, "one millisecond before arrival the crop still waits");
            At(job.ArrivesAt); yield return true;
            Require(Game.GetPlot(bed, CurrentTime) == CropStage.Watered && Game.SecondsUntilMature(bed, CurrentTime) == 10 &&
                Game.AvailableResidentCount == workers - 1, "arrival starts all ten seconds of growth");
            CheckCropFrame("03-arrival-seed", art.Catalog.Seed);
            bool watered = false;
            for (int millis = 125; millis <= 4875; millis += 125)
            {
                At(job.ArrivesAt + millis); yield return true;
                var actor = FieldResidents.Single(r => r.Key == job.Key);
                if (millis == 3375) CheckCropFrame("05-spinach-sprout", art.Catalog.Stage(seed.Id, "sprout")!.Value, ScreenFoot(actor.Position).X);
                if (watered || actor.Action != 12) continue;
                Tap(ScreenFoot(actor.Position) - new Vector2(0, 24)); yield return true;
                if (!InManor) { Key(KeyCode.Escape); yield return true; }
                Require(FieldResidents.Single(r => r.Key == job.Key).Action == 12 && Game.FieldWorkers[bed].EndsAt == job.EndsAt,
                    "touching the working resident keeps the watering action and its deadline");
                MatchActorFrame(art, Capture("04-resident-watering"), ScreenFoot(actor.Position), "Actor_mole_data", "Actor_mole", [12]);
                Console.WriteLine("A tap during watering kept action 12 and the original maturity deadline.");
                watered = true;
            }
            Require(watered, "the worker plays original watering animation 12 while spinach grows");
            Require(Game.Harvested == harvested && Game.Spinach == stock && Game.Coins == beans &&
                Game.Experience == xp && Game.BonusCurrency == shells, "free spinach pays nothing while growing");
            File.WriteAllLines(checkpoint, new long[] { bed.X, bed.Y, job.Key, job.DispatchedAt, job.GrowsAt, job.EndsAt,
                workers, xp, beans, shells, stock, harvested }.Select(v => v.ToString()));
            Console.WriteLine($"Field ({bed.X},{bed.Y}), job {job.Key}, {job.Route.Count} route tiles, visible movement {walked:F1}px. " +
                $"Dispatch {job.DispatchedAt}, arrival/growth {job.GrowsAt}, maturity {job.EndsAt}. First process exits at growth +4.875s.");
            yield break;
        }

        Require(bed == new Tile((int)saved[0], (int)saved[1]) && Game.FieldWorkers.TryGetValue(bed, out var restored) &&
            restored.Key == saved[2] && restored.GrowsAt == saved[4] &&
            restored.EndsAt == saved[5] && FieldResidents.Any(r => r.Key == saved[2] && r.Site == bed) &&
            Game.AvailableResidentCount == saved[6]-1 && Game.GetPlot(bed, CurrentTime) == CropStage.Watered,
            "a new OS process displays the same attendant and original clock on the same spinach plot");
        CheckCropFrame("06-reopened-field", art.Catalog.Stage(seed.Id, "watered")!.Value);
        At(saved[4] + 8500); yield return true;
        CheckCropFrame("07-spinach-growing", art.Catalog.Stage(seed.Id, "growing")!.Value);
        At(saved[5] - 1); yield return true;
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Watered && Game.AvailableResidentCount == saved[6]-1,
            "the resident remains occupied through the last millisecond of growth");
        At(saved[5]); yield return true;
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Mature && !Game.FieldWorkers.ContainsKey(bed) &&
            !FieldResidents.Any(r => r.Key == saved[2]) && Game.AvailableResidentCount == saved[6] &&
            Game.Experience == saved[7] && Game.Coins == saved[8] && Game.Spinach == saved[10] && Game.Harvested == saved[11],
            "maturity returns the worker and leaves the ripe crop unpaid");
        Rect flag = CropFlagAt(bed);
        MatchScreenArt(Capture("08-ripe-harvest-flag"), "ProductionFlag", flag.X, flag.Y + 49, 6, new(0,49,flag.Width,flag.Height - 49));
        var scales = Render.ScreenScales;
        void Mouse(float x, float y, InputButtonState state) => Input.Dispatch(InputEvent.Mouse(new(
            new(scales.TransX + x*scales.ScaleRatioX, scales.TransY + y*scales.ScaleRatioY), state, InputButtonState.Released, 0)));
        int middle = flag.Y + flag.Height / 2;
        Mouse(flag.X + flag.Width / 2, middle, InputButtonState.Pressed);
        Mouse(flag.X - 45, middle, InputButtonState.Pressed);
        Require(Game.Spinach == saved[10] && Game.GetPlot(bed, CurrentTime) == CropStage.Mature,
            "dragging off a captured harvest flag has not collected the crop yet");
        Mouse(flag.X - 45, middle, InputButtonState.Released); yield return true;
        Require(Game.GetPlantId(bed) == 0 && Game.AvailableResidentCount == saved[6] &&
            Game.Experience == saved[7] + seed.RewardExperience && Game.Coins == saved[8] + seed.RewardGold &&
            Game.BonusCurrency == saved[9] && Game.Spinach == saved[10]+1 && Game.Harvested == saved[11]+1,
            "release outside the original flag still harvests its captured bed exactly once");
        var disk = ReadIslandEstate();
        Require(disk.GetPlantId(bed) == 0 && disk.FieldWorkers.Count == 0 && disk.Spinach == Game.Spinach &&
            disk.Harvested == Game.Harvested && disk.Coins == Game.Coins && disk.Experience == Game.Experience,
            "the normal harvest transaction saves both the empty bed and its proceeds");
        Capture("09-harvested-field");
        Console.WriteLine($"Reload +6s, original job {saved[2]} and deadline {saved[5]}. At maturity workers {saved[6]-1} -> {saved[6]}. " +
            $"Released 45px outside the ripe flag: spinach {saved[10]} -> {Game.Spinach}, beans {saved[8]} -> {Game.Coins}, XP {saved[7]} -> {Game.Experience}.");
    }

    private void MatchWaitingPreview(ManorContent art, ArtRegion crop, Vector2 foot, int[] empty, int[] planted)
    {
        var texture = art.Picture(crop.Id);
        var pixels = new int[texture.Width * texture.Height];
        Render.GraphicsDriver.GetImageData(texture, pixels);
        int left = (int)MathF.Round(foot.X - crop.Source.Width * .5f), top = (int)MathF.Round(foot.Y - crop.Source.Height);
        int tested = 0, matches = 0;
        for (int y = 1; y < crop.Source.Height; y += 2)
        for (int x = 1; x < crop.Source.Width; x += 2)
        {
            int sprite = pixels[(crop.Source.Y+y) * texture.Width + crop.Source.X+x];
            if ((uint)sprite >> 24 != 255) continue;
            int i = (top+y)*Width+left+x;
            bool matchesAlpha = true;
            for (int shift = 0; shift < 24; shift += 8)
            {
                int baseColor = (empty[i] >> shift) & 255, cropColor = (sprite >> shift) & 255;
                int expected = (baseColor * 155 + cropColor * 100 + 127) / 255;
                matchesAlpha &= Math.Abs(expected - ((planted[i] >> shift) & 255)) <= 5;
            }
            tested++;
            if (matchesAlpha) matches++;
        }
        Require(tested > 30 && matches >= tested * .8, $"the waiting order uses its finished sprite at alpha 100/255: {matches}/{tested} pixels");
        Console.WriteLine($"Pending order: {matches}/{tested} opaque source samples match alpha 100/255 over the site.");
    }
}
