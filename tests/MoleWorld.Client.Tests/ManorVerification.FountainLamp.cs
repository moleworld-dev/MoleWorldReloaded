using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Client.Scenery;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool FountainLampSession { get; init; }

    private IEnumerable<bool> VerifyFountainLampHandoff(bool resume)
    {
        const int fountain = 14057, blue = 14046, pink = 14047;
        const int fountainSeconds = 2700, lampSeconds = 300, fountainPrice = 800, lampPrice = 200;
        const int fountainXp = 315, lampXp = 78, reward50 = 310, reward51 = 335;
        const int startBeans = 1800, startXp = 54450;
        const int afterOrders = startBeans - fountainPrice - 2 * lampPrice, duringLampsXp = startXp + fountainXp + reward50;
        const string estateKey = "manor/home.bin";
        string checkpoint = Path.Combine(runRoot, "lamp-worksites.txt");
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var catalog = ManorCatalog.Default;
        Require(catalog.FindQuest(50) is { TakeLevel: 14, Action: "req_own", Quantity: 1, Experience: reward50 } first &&
            first.Objects.SequenceEqual([fountain, 14060]) && catalog.FindItem(fountain) is { BuildSeconds: fountainSeconds, CostGold: fountainPrice } &&
            catalog.FindQuest(51) is { Action: "req_own", Quantity: 2, Experience: reward51, Story: 21 } lamps &&
            lamps.Objects.SequenceEqual([blue, pink]) && new[] { blue, pink }.All(id => catalog.FindItem(id) is
                { BuildSeconds: lampSeconds, CostGold: lampPrice } lamp && lamp.Field("need_farmer_to_build") == 1),
            "one original fountain and two eligible five-minute streetlights are distinct completed-ownership tasks");

        (int Chapter, int Line) Bookmark()
        {
            byte[]? bytes = Storage!.UserData.Read(HandoffStoryKey);
            Require(bytes is { Length: 12 } && bytes.AsSpan(0, 4).SequenceEqual("MWS2"u8), "the campaign bookmark stays readable");
            return (BitConverter.ToInt32(bytes!, 4), BitConverter.ToInt32(bytes!, 8));
        }

        Vector2 Foot(Tile site) => ToScreen(site) + scene.BedFoot(site) - scene.Center(site);
        void At(long instant)
        {
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(instant);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
        }

        void CheckProduct(int[] frame, int id)
        {
            var icon = art.Catalog.Icon(id)!.Value;
            int w = icon.Source.Width, h = icon.Source.Height;
            MatchMapArt(art, frame, icon, new(54 + (207 - w) / 2, 350 + (207 - h) / 2, w, h), null,
                $"focused original product {id}");
        }

        Tile MovePreview(int id, Vector2 desired)
        {
            var item = catalog.FindItem(id)!;
            Tile site = (from x in Enumerable.Range(0, Game.Map.Width)
                         from y in Enumerable.Range(0, Game.Map.Height)
                         let cell = new Tile(x, y)
                         where InMapView(ToScreen(cell)) && Game.CanPreviewPlacement(null, cell, id, false, false)
                         orderby Vector2.DistanceSquared(ToScreen(cell), desired)
                         select cell).First();
            if (PreviewTile is {} from && from != site) DragBuilding(from, site);
            Require(PreviewTile == site, $"the preview for {id} moves to a legal free site");
            return site;
        }

        IEnumerable<bool> PlaceOrder(int id, Tile tile, int price, int duration)
        {
            int money = Game.Coins, xp = Game.Experience, progress = Game.QuestProgress, available = Game.AvailableResidentCount;
            TapEditTool(0); yield return true;
            Require(Game.Coins == money - price && Game.Experience == xp && Game.QuestProgress == progress &&
                Game.GetStructureId(tile) == id && Game.GetLand(tile) == LandStage.Building && Game.OwnedCount(id) == 0,
                $"placing {id} creates a paid worksite without XP or owned-object credit");
            At(Game.ResidenceWorkers[tile].OrderedAt + 100); yield return true;
            var assigned = Game.ResidenceWorkers[tile];
            Require(assigned.Route.Count > 0 && assigned.ArrivesAt > assigned.DispatchedAt && Game.AvailableResidentCount == available - 1,
                $"a resident goes to the original {id} worksite");
            At(assigned.ArrivesAt); yield return true;
            Require(Game.ResidenceWorkers[tile].StartedAt == assigned.ArrivesAt &&
                Game.GetConstructionQuote(tile, testTime) is { } quote && quote.DurationSeconds == duration &&
                ResidenceResidents.Any(actor => actor.Site == tile && actor.Action == 7),
                $"the {duration}s timer begins when the builder reaches {id}");
        }

        if (!resume)
        {
            DateTime morning = new(2026, 1, 2, 8, 0, 0);
            testTime = new DateTimeOffset(morning, TimeZoneInfo.Local.GetUtcOffset(morning));
            var objects = scene.InitialObjects.Select(item => item.Id == FarmGame.LandId ? item with { Crop = 0 } : item);
            var estate = FarmGame.CreateEstate(scene.Map, testTime, objects, startTutorial: true);
            var active = typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!;
            var xp = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
            active.SetValue(estate, 52);
            xp.SetValue(estate, startXp);
            estate.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
            active.SetValue(estate, 50);
            xp.SetValue(estate, startXp);
            typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, startBeans);
            Storage!.UserData.Write(estateKey, estate.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
            Tap(new(512, 686));
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 50 && Game.AwaitingQuestAcceptance && Game.Level == 14 &&
                NightEffectsEnabled, "a level-fourteen manor receives the fountain task with the normal night option enabled");
            Tap(new(893, 703)); yield return true;
            int[] fountainShelf = Capture("01-fountain-shop");
            var body = art.Catalog.Icon(fountain)!.Value;
            var shelfStrip = new Rect(body.Source.X, body.Source.Y + 36, body.Source.Width, 17);
            MatchScreenArt(fountainShelf, body.Id, 126, 468, 8, shelfStrip);
            for (int frame = 0; frame < 3; frame++) base.OnUpdate(TimeSpan.FromMilliseconds(100));
            yield return true;
            Require(Changed(fountainShelf, ReadFrame(), new(111, 375, 95, 75)) > 60,
                "the original fountain water animates on its directly focused shop card");
            Tap(new(266, 683)); yield return true;
            Require(EditingObject && Game.SelectedConstructionId == fountain, "the quest store selects the first original fountain variant");
            Tile fountainSite = MovePreview(fountain, new(565, 465));
            foreach (bool frame in PlaceOrder(fountain, fountainSite, fountainPrice, fountainSeconds)) yield return frame;
            Capture("02-fountain-builder");
            long fountainDue = Game.ResidenceWorkers[fountainSite].EndsAt;
            At(fountainDue - 1); yield return true;
            Require(!Game.CanClaimQuest && Game.QuestProgress == 0 && Game.Experience == startXp, "the fountain does not count early");
            At(fountainDue); yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 50 && Game.CanClaimQuest && Game.OwnedCount(fountain) == 1 &&
                Game.Experience == startXp + fountainXp, "fountain completion opens #50's unpaid receipt");
            MatchScreenArt(Capture("03-fountain-completion"), "QuestXp", 454, 647, 8);
            Key(KeyCode.Escape); yield return true;
            Require(InManor && Game.CanClaimQuest, "the player can still place another order before claiming the fountain reward");

            Tap(new(946, 711)); SelectStoreItem(pink); Tap(new(266, 683)); yield return true;
            Require(EditingObject && Game.SelectedConstructionId == pink, "the actual decorations shelf sells a pink streetlight before #51 starts");
            Tile pinkSite = MovePreview(pink, new(676, 465));
            foreach (bool frame in PlaceOrder(pink, pinkSite, lampPrice, lampSeconds)) yield return frame;
            long pinkDue = Game.ResidenceWorkers[pinkSite].EndsAt;
            Key(KeyCode.Tab); yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 50 && Game.CanClaimQuest, "the fountain receipt remains available while the pink lamp is under construction");
            Tap(new(893, 703));
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 51 && Game.AwaitingQuestAcceptance && Game.Experience == duringLampsXp &&
                Game.GetLand(pinkSite) == LandStage.Building && Game.QuestProgress == 0 && Bookmark() == (21, -1),
                "claiming the fountain's 310 XP offers two streetlights while the pink one is still in progress");
            Capture("04-streetlight-task");
            Tap(new(893, 703)); yield return true;
            CheckProduct(Capture("05-blue-streetlight-shop"), blue);
            Require(Game.QuestProgress == 0 && !Game.CanClaimQuest, "accepting #51 does not immediately credit a scaffold");
            Tap(new(266, 683)); yield return true;
            Require(EditingObject && Game.SelectedConstructionId == blue, "the quest counter selects an unpaid blue streetlight");
            Tile blueSite = MovePreview(blue, new(810, 460));
            foreach (bool frame in PlaceOrder(blue, blueSite, lampPrice, lampSeconds)) yield return frame;
            long blueDue = Game.ResidenceWorkers[blueSite].EndsAt;
            Require(pinkDue > testTime.ToUnixTimeMilliseconds() + 15000 && pinkDue < blueDue && Game.QuestProgress == 0 &&
                Game.Coins == afterOrders && Game.Experience == duringLampsXp && Game.ResidenceWorkers.Count == 2,
                "pink and blue are both paid unfinished worksites, with the earlier pink order due first");
            Capture("06-two-streetlight-worksites");
            File.WriteAllLines(checkpoint, new long[] { fountainSite.X, fountainSite.Y, pinkSite.X, pinkSite.Y, pinkDue,
                blueSite.X, blueSite.Y, blueDue, Game.ResidentCount }.Select(n => n.ToString()));
            Console.WriteLine($"#50 paid {fountainPrice}, built {fountainSeconds}s and manually claimed {reward50} XP. Pink lamp {pinkSite} started before #51, blue {blueSite} after. Both saved while unfinished at {Game.Coins} beans.");
            yield break;
        }

        long[] row = File.ReadAllLines(checkpoint).Select(long.Parse).ToArray();
        Tile fountainTile = new((int)row[0], (int)row[1]), pinkTile = new((int)row[2], (int)row[3]), blueTile = new((int)row[5], (int)row[6]);
        long firstDue = row[4], lastDue = row[7];
        int residents = (int)row[8];
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(firstDue - 15000);
        Tap(new(512, 686)); yield return true;
        Require(InManor && NightEffectsEnabled && Game.ActiveQuestId == 51 && !Game.AwaitingQuestAcceptance &&
            Game.GetLand(pinkTile) == LandStage.Building && Game.GetLand(blueTile) == LandStage.Building &&
            Game.OwnedCount(fountain) == 1 && Game.Coins == afterOrders && Game.Experience == duringLampsXp && Game.QuestProgress == 0,
            "cold entry keeps the accepted task, completed fountain and two unfinished paid streetlights");
        At(firstDue - 14900); yield return true;
        Require(Game.AvailableResidentCount == residents - 2 && Game.ResidenceWorkers[pinkTile].EndsAt == firstDue &&
            Game.ResidenceWorkers[blueTile].EndsAt == lastDue, "the cold callback restores both builders without restarting either timer");
        At(firstDue - 1); yield return true;
        Require(Game.QuestProgress == 0 && !Game.CanClaimQuest, "neither lamp counts before its saved deadline");
        At(firstDue); yield return true;
        Require(InManor && Game.GetLand(pinkTile) == LandStage.Ready && Game.GetLand(blueTile) == LandStage.Building &&
            Game.QuestProgress == 1 && !Game.CanClaimQuest && Game.Experience == duringLampsXp + lampXp,
            "the pink scaffold started before acceptance counts when it finishes after acceptance");
        Capture("07-one-streetlight-after-reload");
        At(lastDue); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 51 && Game.GetLand(blueTile) == LandStage.Ready &&
            Game.CanClaimQuest && Game.QuestProgress == 2 && Game.Experience == duringLampsXp + 2 * lampXp &&
            Game.AvailableResidentCount == residents && Bookmark() == (21, -1),
            "the second mixed color unlocks the unclaimed #51 receipt without opening chapter 21 prematurely");
        MatchScreenArt(Capture("08-mixed-streetlights-reward"), "QuestXp", 454, 647, 8);
        Key(KeyCode.Escape); yield return true;
        for (int frame = 0; frame < 31; frame++) base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;
        Require(InManor && ManorNight.Stage(testTime) < 0, "the mixed lights can be inspected under daylight first");
        int[] day = Capture("09-fountain-and-lamps-day");
        var fountainBody = art.Catalog.World(fountain)!.Value;
        Vector2 fountainFoot = Foot(fountainTile);
        var bodyStrip = new Rect(fountainBody.Source.X, fountainBody.Source.Y + 36, fountainBody.Source.Width, 17);
        MatchScreenArt(day, fountainBody.Id, (int)MathF.Round(fountainFoot.X - fountainBody.Source.Width * .5f),
            (int)MathF.Round(fountainFoot.Y - bodyStrip.Height), 8, bodyStrip);
        foreach (var (id, tile) in new[] { (pink, pinkTile), (blue, blueTile) })
        {
            var body = art.Catalog.World(id)!.Value;
            Vector2 foot = Foot(tile);
            MatchMapArt(art, day, body, new((int)MathF.Round(foot.X - body.Source.Width * .5f),
                (int)MathF.Round(foot.Y - body.Source.Height), body.Source.Width, body.Source.Height), null, $"original day lamp {id}");
        }
        var camera = ManorCameraReference();
        int balance = Game.Coins, experience = Game.Experience;
        Tap(ToScreen(fountainTile)); yield return true;
        Require(InManor && ManorCameraReference() == camera && Game.Coins == balance && Game.Experience == experience,
            "touching the finished fountain remains in the manor without panning, charging or reopening the worksite");
        if (Audio != null) Require(PlayingFarmSound(fountain), "the completed fountain plays its original SOUND_021 when touched");
        var local = testTime.LocalDateTime.Date.AddHours(22);
        At(new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)).ToUnixTimeMilliseconds()); yield return true;
        Require(ManorNight.Stage(testTime) == 5, "the normal settings produce the original deep-night tint");
        int[] night = Capture("10-fountain-and-lamps-night");
        VerifyTerrainShade(day, night, (21, 36, 64));
        foreach (var (id, tile) in new[] { (pink, pinkTile), (blue, blueTile) })
        {
            Vector2 foot = Foot(tile);
            int x = (int)MathF.Round(foot.X - art.Catalog.World(id)!.Value.Source.Width * .5f) + 15;
            int y = (int)MathF.Round(foot.Y) - 52;
            Require(IsLit(night, x, y, day[y * Width + x]), $"the original 70px glow appears at the correct {id} light anchor ({x},{y})");
        }

        Key(KeyCode.Tab); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 51 && Game.CanClaimQuest, "the mixed-lamp receipt can be manually reopened after seeing the finished items");
        Tap(new(893, 703));
        for (int i = 0; i < 30 && !InCampaign; i++) yield return true;
        int finalXp = duringLampsXp + 2 * lampXp + reward51;
        Require(InCampaign && Bookmark() == (21, 0) && Game.ActiveQuestId == 52 && Game.IsQuestCompleted(51) && Game.Experience == finalXp,
            "the manual 335 XP receipt opens chapter 21 exactly once");
        VerifyStoryPixels(Capture("11-chapter-21"), "StoryTheme_5", 0, 0, false, 140);
        for (int line = 0; line < 4; line++)
        {
            Tap(new(640, 180));
            if (Bookmark() == (21, line)) Tap(new(640, 180));
            Require(line < 3 ? InCampaign && Bookmark() == (21, line + 1) : !InCampaign && Bookmark() == (22, -1),
                $"chapter 21 advances through original line {line + 1}");
            yield return true;
        }
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 52 && Game.AwaitingQuestAcceptance && Game.Experience == finalXp,
            "the chapter ends before the next offer, with no repeated payout");
        Capture("12-next-task-after-chapter");
        byte[]? bytes = Storage!.UserData.Read(estateKey);
        Require(bytes != null && FarmGame.TryLoad(scene.Map, bytes, testTime, out var disk) && disk.IsQuestCompleted(51) &&
            disk.Coins == afterOrders && disk.Experience == finalXp && disk.OwnedCount(fountain) == 1 &&
            disk.OwnedCount(pink) == 1 && disk.OwnedCount(blue) == 1, "the completed objects and receipts persist in the actual manor file");
        Console.WriteLine($"Cold recovery: first pink lamp credited 1/2 at completion, blue reached 2/2. Both original glows appeared at night. #51 +{reward51} XP, chapter 21, then #52, final {Game.Coins} beans and {Game.Experience} XP.");
    }
}
