using WindEngine.Input;
using System.Buffers.Binary;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool LumberQuestHandoffSession { get; init; }
    internal string? LumberQuestSourceManor { get; init; }

    private void PrepareLumberQuestSource()
    {
        Require(Storage!.UserData.Read("manor/home.bin") == null, "the prior manor may only be copied into a fresh test directory");
        foreach (string file in new[] { "home.bin", "home-level.bin", "home-story.bin" })
            Storage.UserData.Write("manor/" + file, File.ReadAllBytes(Path.Combine(LumberQuestSourceManor!, file)));
    }

    private IEnumerable<bool> VerifyLumberQuestHandoff(bool resume)
    {
        const int pumpkin = 3008, bean = 3009, mill = FarmGame.LumberMillId;
        const int startingBeans = 452, startingXp = 4369, pumpkins = 4, reward18 = 1050;
        const int buildDuration = 3600, price = 200, baseBuildXp = 70, buildXp = 72, reward19 = 180;
        const int boughtBeans = startingBeans + pumpkins * (8 - 3) - price;
        const int boughtXp = startingXp + pumpkins * 16 + reward18;
        const int productionDuration = 43200;
        const string estateKey = "manor/home.bin";
        string checkpoint = Path.Combine(runRoot, "lumber-construction-checkpoint.txt");
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var bed = scene.InitialObjects.Single(item => item.Id == FarmGame.LandId).Site;
        var catalog = ManorCatalog.Default;
        var millItem = catalog.FindItem(mill)!;
        Require(millItem is { Name: "木料厂", CostGold: price, BuildSeconds: buildDuration, RewardExperience: baseBuildXp } &&
            millItem.Field("need_farmer_to_build") == 1 && millItem.Field("use_cool_down") == productionDuration &&
            catalog.FindQuest(19) is { Action: "req_own", Quantity: 1, Experience: reward19 } own && own.Objects.SequenceEqual([mill]),
            "the original #19 requires one completed mill with a one-hour construction timer");

        (int Chapter, int Line) Bookmark()
        {
            byte[]? data = Storage!.UserData.Read(HandoffStoryKey);
            Require(data is { Length: 12 } && data.AsSpan(0, 4).SequenceEqual("MWS2"u8), "saved campaign bookmark");
            return (BitConverter.ToInt32(data!, 4), BitConverter.ToInt32(data!, 8));
        }

        void At(long stamp)
        {
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(stamp);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
        }

        IEnumerable<bool> GrowAndHarvest(int id, int count, string? firstSeed, string? firstRipe)
        {
            var crop = catalog.FindItem(id)!;
            int coins = Game.Coins, xp = Game.Experience, owned = Game.InventoryCount(id);
            Tap(ToScreen(bed)); yield return true;
            Require(ChoosingSeed, "tapping the empty field opens the seed list");
            for (int row = 0; row < 40 && FocusedFieldSeedId != id; row++) Key(KeyCode.Down);
            Require(FocusedFieldSeedId == id, $"the real seed list focuses {crop.Name}");
            if (firstSeed != null) { yield return true; Capture(firstSeed); }
            Key(KeyCode.Return); yield return true;
            Require(InManor && Game.GetPlantId(bed) == id && Game.Coins == coins - crop.CostGold && Game.QuestProgress == count,
                $"sowing {crop.Name} pays {crop.CostGold} beans without harvest credit");
            var job = Game.FieldWorkers[bed];
            Require(job.EndsAt - job.GrowsAt == crop.BuildSeconds * 1000L, "resident growth uses the original duration");
            At(job.EndsAt); yield return true;
            Require(Game.GetPlot(bed, testTime) == CropStage.Mature, $"{crop.Name} ripens in the farming update");
            if (firstRipe != null) Capture(firstRipe);
            Tap(ToScreen(bed)); yield return true;
            Require(Game.GetPlot(bed, testTime) == CropStage.Empty && Game.InventoryCount(id) == owned + 1 && Game.QuestProgress == count + 1 &&
                Game.Coins == coins - crop.CostGold + crop.RewardGold && Game.Experience == xp + crop.RewardExperience,
                $"harvesting {crop.Name} adds only one fruit, {crop.RewardGold} beans, and {crop.RewardExperience} XP");
        }

        if (!resume)
        {
            byte[] original = Storage!.UserData.Read(estateKey)!;
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(BinaryPrimitives.ReadInt64LittleEndian(original.AsSpan(5)));
            Tap(new(512, 686)); yield return true;
            Require(InManor && Game.ActiveQuestId == 18 && !Game.AwaitingQuestAcceptance && Game.QuestProgress == 0 &&
                Game.Coins == startingBeans && Game.Experience == startingXp && Bookmark() == (9, -1),
                "the previous #17-to-#18 route's real save opens with the accepted pumpkin task and original wallet");
            Require(Game.ActiveQuest is { Action: "req_harvest", Quantity: pumpkins, Experience: reward18, Story: 9 } task &&
                task.Objects.SequenceEqual([pumpkin]), "the original second riddle asks for four pumpkins");
            for (int count = 0; count < pumpkins; count++)
            {
                foreach (bool frame in GrowAndHarvest(pumpkin, count, count == 0 ? "01-pumpkin-seed" : null,
                    count == 0 ? "02-ripe-pumpkin" : null)) yield return frame;
                Require(Game.ActiveQuestId == 18 && Game.CanClaimQuest == (count + 1 == pumpkins), "only pumpkin number four unlocks the reward");
            }
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.CanClaimQuest, "the fourth pumpkin presents the #18 receipt");
            MatchScreenArt(Capture("03-pumpkin-reward"), "QuestXp", 454, 647, 8);
            Tap(new(893, 703));
            for (int i = 0; i < 90 && !InCampaign; i++) yield return true;
            Require(InCampaign && Bookmark() == (9, 0) && Game.IsQuestCompleted(18) && Game.ActiveQuestId == 19 &&
                Game.Coins == startingBeans + pumpkins * (8 - 3) && Game.Experience == boughtXp,
                "collecting 1050 XP opens chapter nine before the mill quest");
            VerifyStoryPixels(Capture("04-chapter-nine"), "StoryTheme_2", 0, 0, false, 140);
            for (int line = 0; line < 5; line++)
            {
                Tap(new(640, 180));
                if (Bookmark() == (9, line)) Tap(new(640, 180));
                Require(line < 4 ? InCampaign && Bookmark() == (9, line + 1) : !InCampaign && Bookmark() == (10, -1),
                    $"chapter nine advances through original line {line + 1}");
                yield return true;
            }
            for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
            Require(InMainQuestDialog && Game.ActiveQuestId == 19 && Game.AwaitingQuestAcceptance && Game.QuestProgress == 0 && Game.OwnedCount(mill) == 0,
                "chapter nine hands off to Puti's #19 mill offer");
            Capture("05-mill-offer");
            Tap(new(893, 703)); yield return true;
            var product = art.Catalog.Icon(mill)!.Value;
            float ratio = Math.Max(product.Source.Width, product.Source.Height) / 207f;
            float scale = ratio > .90f / .85f ? 1 / ratio : 1;
            int w = (int)MathF.Round(product.Source.Width * scale), h = (int)MathF.Round(product.Source.Height * scale);
            MatchMapArt(art, Capture("06-mill-shop"), product, new(54 + (207 - w) / 2, 350 + (207 - h) / 2, w, h), null, "focused 木料厂 product");
            Tap(new(266, 683)); yield return true;
            Require(InManor && EditingObject && Game.SelectedConstructionId == mill && Game.Coins == boughtBeans + price,
                "the directly focused mill opens an unpaid placement preview");
            Tile site = (from x in Enumerable.Range(0, Game.Map.Width)
                         from y in Enumerable.Range(0, Game.Map.Height)
                         let point = new Tile(x, y)
                         where InMapView(ToScreen(point)) && Game.CanPreviewPlacement(null, point, mill, false, false)
                         orderby Vector2.DistanceSquared(ToScreen(point), new Vector2(550, 420))
                         select point).First();
            if (PreviewTile is {} from && from != site) DragBuilding(from, site);
            Require(PreviewTile == site, "the mill preview is on a legal plot");
            yield return true;
            Rect confirm = EditToolRect(0);
            MatchScreenArt(Capture("07-mill-placement"), "EditConfirm", confirm.X, confirm.Y, 8);
            int workers = Game.AvailableResidentCount;
            TapEditTool(0); yield return true;
            Require(Game.GetStructureId(site) == mill && Game.GetLand(site) == LandStage.Building && Game.OwnedCount(mill) == 0 &&
                Game.QuestProgress == 0 && !Game.CanClaimQuest && Game.Coins == boughtBeans && Game.Experience == boughtXp,
                "the green check charges 200 beans but an unfinished mill does not count as owned");
            long ordered = Game.ResidenceWorkers[site].OrderedAt;
            At(ordered + 100); yield return true;
            var assigned = Game.ResidenceWorkers[site];
            Require(assigned.Route.Count > 0 && assigned.ArrivesAt > assigned.DispatchedAt && Game.AvailableResidentCount == workers - 1 &&
                Game.GetConstructionQuote(site, testTime) is { DurationSeconds: buildDuration, RemainingSeconds: buildDuration },
                "one resident is actually assigned and construction waits until arrival");
            Capture("08-mill-builder-dispatched");
            At(assigned.ArrivesAt); yield return true;
            var construction = Game.ResidenceWorkers[site];
            Require(construction.StartedAt == assigned.ArrivesAt && construction.EndsAt == assigned.ArrivesAt + buildDuration * 1000L &&
                ResidenceResidents.Any(actor => actor.Key == construction.Key && actor.Action == 7),
                "the actual wood-mill builder begins hammering at the worksite and starts one hour");
            Capture("09-mill-builder-working");
            At(construction.StartedAt + 60000); yield return true;
            File.WriteAllLines(checkpoint, new long[] { site.X, site.Y, construction.StartedAt, construction.EndsAt, workers }.Select(n => n.ToString()));
            Console.WriteLine($"#18 four pumpkins and 1050 XP, chapter 9 five lines. #19 bought mill {site} for {price}; construction starts on arrival and uses one resident for {buildDuration}s.");
            yield break;
        }

        long[] record = File.ReadAllLines(checkpoint).Select(long.Parse).ToArray();
        var millSite = new Tile((int)record[0], (int)record[1]);
        long start = record[2], due = record[3];
        int population = (int)record[4];
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(start + buildDuration * 500L);
        Tap(new(512, 686)); yield return true;
        Require(InManor && Game.ActiveQuestId == 19 && Game.GetStructureId(millSite) == mill && Game.GetLand(millSite) == LandStage.Building &&
            Game.GetConstructionQuote(millSite, testTime) is { RemainingSeconds: 1800, ProgressPercent: 50 } &&
            Game.OwnedCount(mill) == 0 && Game.QuestProgress == 0 && !Game.CanClaimQuest &&
            Game.Coins == boughtBeans && Game.Experience == boughtXp && Game.AvailableResidentCount == population,
            $"cold process at thirty minutes restores the worksite and no task credit: quote {Game.GetConstructionQuote(millSite, testTime)}, " +
            $"residents {Game.AvailableResidentCount}, coins {Game.Coins}, XP {Game.Experience}");
        At(start + buildDuration * 500L + 100); yield return true;
        var resumedWork = Game.ResidenceWorkers[millSite];
        Require(Game.AvailableResidentCount == population - 1 && ResidenceResidents.Any(actor => actor.Site == millSite) &&
            resumedWork.StartedAt == start && resumedWork.EndsAt == due,
            "the cold worksite callback recreates its builder without resetting the saved clock");
        At(resumedWork.ArrivesAt); yield return true;
        Require(ResidenceResidents.Any(actor => actor.Site == millSite && actor.Action == 7),
            "the recovered builder takes the final step and hammers at the site");
        if (!InMapView(ToScreen(millSite))) PanManorTo(millSite, new(540, 445));
        Tap(ToScreen(millSite)); yield return true;
        Require(InConstructionInfo, "reopening the unfinished mill displays construction details");
        MatchScreenArt(Capture("10-mill-cold-half-progress"), "FieldClose", 945, 10, 8);
        At(due - 1); yield return true;
        Require(Game.GetLand(millSite) == LandStage.Building && Game.GetConstructionQuote(millSite, testTime) is { RemainingSeconds: 0 } &&
            !Game.CanClaimQuest && Game.QuestProgress == 0 && Game.Experience == boughtXp,
            "the last millisecond of real construction cannot award #19");
        At(due); yield return true;
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(Game.ActiveQuestId == 19 && Game.GetLand(millSite) == LandStage.Ready && Game.OwnedCount(mill) == 1 &&
            Game.CanClaimQuest && Game.QuestProgress == 1 && Game.Experience == boughtXp + buildXp && Game.Coins == boughtBeans &&
            Game.AvailableResidentCount == population && !Game.ResidenceWorkers.ContainsKey(millSite),
            $"the exact deadline returns the builder and awards 72 XP with the level-eight rate: land {Game.GetLand(millSite)}, " +
            $"quest {Game.ActiveQuestId}/{Game.QuestProgress}, owned {Game.OwnedCount(mill)}, claimable {Game.CanClaimQuest}, " +
            $"XP {Game.Experience}, beans {Game.Coins}, staff {Game.AvailableResidentCount}, worksite {Game.ResidenceWorkers.ContainsKey(millSite)}");
        Require(InMainQuestDialog, $"the completed mill presents the first #19 receipt (manor {InManor}, construction {InConstructionInfo})");
        MatchScreenArt(Capture("11-mill-quest-first-receipt"), "QuestXp", 454, 647, 8);
        Key(KeyCode.Escape); yield return true;
        Require(InManor && Game.CanClaimQuest && Game.Experience == boughtXp + buildXp, "leaving the receipt keeps it available and unpaid");
        Capture("12-mill-completed");
        Key(KeyCode.Tab); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 19 && Game.CanClaimQuest, "the mill receipt reopens after returning to the manor");
        Tap(new(893, 703));
        for (int i = 0; i < 30 && !InMainQuestDialog; i++) yield return true;
        Require(InMainQuestDialog && Game.ActiveQuest is { Id: 20, Title: "知道豆角是什么吗？", Action: "req_harvest", Quantity: 6 } next &&
            next.Objects.SequenceEqual([bean]) && Game.AwaitingQuestAcceptance && Game.IsQuestCompleted(19) &&
            Game.Experience == boughtXp + buildXp + reward19 && Bookmark() == (10, -1),
            "the mill receipt grants 180 XP and immediately presents Puti's six-bean task");
        MatchScreenArt(Capture("13-bean-offer"), "QuestConfirm", 832, 677, 8);
        Tap(new(893, 703)); yield return true;
        Require(InManor && !Game.AwaitingQuestAcceptance && Game.QuestProgress == 0, "accepting #20 leaves the player in the manor");
        if (!InMapView(ToScreen(bed))) PanManorTo(bed, new(490, 415));
        foreach (bool frame in GrowAndHarvest(bean, 0, "14-bean-seed", "15-ripe-bean")) yield return frame;
        Require(Game.ActiveQuestId == 20 && Game.QuestProgress == 1 && !Game.CanClaimQuest, "the first real bean harvest counts one of six");

        var output = Game.GetProduction(millSite, testTime);
        Require(output is { IntervalSeconds: productionDuration, Coins: 30, Experience: 60, Contributors.Count: 0 } &&
            !Game.IsProductionReady(millSite, testTime), "initial mill output has a twelve-hour cooldown and the base yield with no nearby logs");
        if (!InMapView(ToScreen(millSite))) PanManorTo(millSite, new(540, 445));
        Tap(ToScreen(millSite)); yield return true;
        Require(InBuildingInfo && InformationBuildingSite == millSite, "touching the finished mill during cooldown opens its output detail card");
        Capture("15a-mill-output-cooldown");
        Key(KeyCode.Escape); yield return true;
        At(due + productionDuration * 1000L - 1); yield return true;
        Require(!Game.IsProductionReady(millSite, testTime), "wood-mill output remains unavailable until the production deadline");
        At(due + productionDuration * 1000L); yield return true;
        Require(Game.IsProductionReady(millSite, testTime), "the wood-mill output flag is ready at the production deadline");
        int gold = Game.Coins, experience = Game.Experience;
        Rect flag = ProductionFlagAt(millSite);
        var mark = art.Picture("LumberOutput");
        MatchScreenArt(Capture("16-mill-output-ready"), "LumberOutput", flag.X + (flag.Width - mark.Width) / 2,
            flag.Y + (int)MathF.Round(.4f * flag.Height - .5f * mark.Height), 8);
        var camera = ManorCameraReference();
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        Require(Game.Coins == gold + 30 && Game.Experience == experience + 60 && !Game.IsProductionReady(millSite, testTime) &&
            ManorCameraReference() == camera &&
            Game.QuestProgress == 1, "tapping the real mill flag pays the base output once and resets its cooldown");
        yield return true;
        int[] collected = Capture("17-mill-output-collected");
        Vector2 foot = ToScreen(millSite) + scene.BedFoot(millSite) - scene.Center(millSite);
        MatchMapAmount(art, collected, foot - new Vector2(18, 99), "FieldGold", "+30");
        MatchMapAmount(art, collected, foot - new Vector2(18, 75), "FieldXp", "+60");
        var bytes = Storage!.UserData.Read(estateKey);
        Require(bytes != null && FarmGame.TryLoad(scene.Map, bytes, testTime, out var disk) && disk.ActiveQuestId == 20 &&
            disk.QuestProgress == 1 && disk.OwnedCount(mill) == 1 && !disk.IsProductionReady(millSite, testTime) &&
            disk.Coins == Game.Coins && disk.Experience == Game.Experience, "disk retains the mill, output cooldown, and #20 progress");
        Console.WriteLine($"#19 cold start at half complete, one-hour deadline made it claimable, then paid 180 XP. #20 accepted, harvested 1/6. Collected mill output once, final {Game.Coins} beans, {Game.Experience} XP.");
    }
}
