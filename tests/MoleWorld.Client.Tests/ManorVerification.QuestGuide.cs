using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool QuestGuideSession { get; init; }
    internal bool TutorialEditReturnSession { get; init; }

    private IEnumerable<bool> VerifyTutorialEditReturn()
    {
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var seed = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects, startTutorial: true);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(seed, 12);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(seed, 1100);
        Storage!.UserData.Write("manor/home.bin", seed.Save());
        Tap(new(512, 686));
        base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;
        Tap(new(893, 703));
        yield return true;
        Require(InManor && !Game.CanClaimQuest && !Game.AwaitingTutorialAcceptance, "accepted the original edit task");
        Tap(new(950, 725)); yield return true;
        Tap(new(701, 131)); yield return true;
        int xp = Game.Experience;
        Require(InManor && Game.CanClaimQuest && !InMainQuestDialog, "entering layout completes the task underneath the store");
        Tap(new(940, 725)); yield return true;
        Require(!InManor && !InMainQuestDialog && Game.CanClaimQuest && Game.Experience == xp,
            "leaving layout restores the same shop and still defers the reward");
        Capture("01-back-in-shop");
        Tap(new(963, 108));
        base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;
        Require(InMainQuestDialog && Game.CanClaimQuest, "closing the shop presents the pending completion");
        Capture("02-reward-after-store");
        Tap(new(893, 703)); yield return true;
        Require(Game.IsQuestCompleted(12) && Game.ActiveQuestId == 13 && Game.Experience == xp + 150,
            "closing the completion dialogue awarded 150 XP and advanced to quest 13");
        Console.WriteLine($"Entered layout, returned to store, exited store, claimed XP {xp}->{Game.Experience}. Quest {Game.ActiveQuestId}.");
    }

    private enum GuideFacing { Down, Right, Left }

    private Vector2 CheckGuideImage(ManorContent art, int[] frame, Vector2 center, GuideFacing facing, bool visible, string label)
    {
        var arrow = art.Picture("CandyGuideArrow");
        int w = arrow.Width, h = arrow.Height;
        Require(w == 69 && h == 66, "the original buttons/arrowdown.png is 69 by 66");
        var source = new int[w*h];
        Render.GraphicsDriver.GetImageData(arrow, source);
        List<(int X, int Y, int Pixel)> ink = [];
        for (int y = 1; y < h-1; y += 2)
        for (int x = 1; x < w-1; x += 2)
        {
            int pixel = source[y*w+x];
            if ((uint)pixel >> 24 != 255) continue;
            // The original 40px animation is subpixel; retain opaque neighborhoods that remain
            // representative when D3D11 linearly filters the moving sprite between pixels.
            bool stable = true;
            for (int sy = -1; sy <= 1; sy++)
            for (int sx = -1; sx <= 1; sx++)
            {
                int neighbor = source[(y+sy)*w+x+sx];
                stable &= (uint)neighbor >> 24 == 255 && IsImageColor(pixel,neighbor,24);
            }
            if (!stable) continue;
            var (dx,dy) = facing switch
            {
                GuideFacing.Right => (y-h/2, w/2-x),
                GuideFacing.Left => (h-1-y-h/2, x-w/2),
                _ => (x-w/2, y-h/2)
            };
            ink.Add((dx,dy,pixel));
        }
        int best = 0;
        Vector2 bestPosition = default;
        for (int shift = -1; shift <= 41; shift++)
        for (int cross = -1; cross <= 1; cross++)
        {
            Vector2 travel = facing switch
            {
                GuideFacing.Right => new(-shift,cross),
                GuideFacing.Left => new(shift,cross),
                _ => new(cross,-shift)
            };
            int cx = (int)MathF.Round(center.X) + (int)travel.X, cy = (int)MathF.Round(center.Y) + (int)travel.Y, matched = 0;
            foreach (var sample in ink)
            {
                int x = cx + sample.X, y = cy + sample.Y;
                if ((uint)x < Width && (uint)y < Height && IsImageColor(frame[y*Width+x], sample.Pixel, 8)) matched++;
            }
            if (matched <= best) continue;
            best = matched;
            bestPosition = new(cx,cy);
        }
        Require(ink.Count >= 150 && (visible ? best >= ink.Count*.86 : best <= ink.Count*.22),
            $"{label}: expected arrow visible={visible}, original samples {best}/{ink.Count} at {bestPosition} (origin {center}, {facing})");
        Console.WriteLine($"{label}: original {facing} arrow {best}/{ink.Count} at {bestPosition}, visible={visible}.");
        return bestPosition;
    }

    private IEnumerable<bool> VerifyQuestGuide()
    {
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        Vector2 sign = new(886,722);
        const int land = FarmGame.LandId;
        Require(Storage.UserData.Read("manor/home.bin") == null && Storage.UserData.Read("manor/home-story.bin") == null,
            "the new-player route requires a previously unused data directory");
        Tap(new(512,686));
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Require(InCampaign && Game.ActiveQuestId == 1 && Game.AwaitingTutorialAcceptance,
            "a real new manor entered the prologue before the player accepted its first assignment");
        for (int i = 0; i < 7; i++)
        {
            // A release during the typewriter reveals the current sentence; a second advances it.
            base.OnUpdate(TimeSpan.FromMilliseconds(30));
            Tap(new(640,180));
            if (i == 0)
            {
                yield return true;
                Require(InCampaign, "the first line is visible");
                var frame = Capture("01-prologue");
                VerifyStoryPixels(frame, "StoryFace_kula",62,507,false,231);
                CheckGuideImage(art, frame, sign, GuideFacing.Right, false, "Prologue");
            }
            Tap(new(640,180));
            byte[]? bookmark = Storage.UserData.Read("manor/home-story.bin");
            Require(bookmark is {Length:12} && (i < 6
                ? InCampaign && BitConverter.ToInt32(bookmark,8) == i+1
                : !InCampaign && BitConverter.ToInt32(bookmark,4) == 2), $"completed prologue line {i+1}");
        }
        yield return true;
        IEnumerable<bool> AwaitDialog(int quest)
        {
            for (int i = 0; i < 12 && !InMainQuestDialog; i++)
            {
                testTime = testTime.AddMilliseconds(100);
                base.OnUpdate(TimeSpan.FromMilliseconds(100));
                yield return true;
            }
            Require(InMainQuestDialog && Game.ActiveQuestId == quest, $"the original quest {quest} dialogue opened automatically");
        }
        foreach (bool frame in AwaitDialog(1)) yield return frame;
        var accept = Capture("02-accept-first-task");
        MatchScreenArt(accept, "QuestConfirm", 832,677,8);
        CheckGuideImage(art, accept, sign, GuideFacing.Right, false, "Quest one offer");
        Tap(new(893,703)); base.OnUpdate(TimeSpan.FromMilliseconds(20)); yield return true;
        Require(InManor && !Game.AwaitingTutorialAcceptance && TutorialGuideCenter == sign && Game.QuestProgress == 0,
            "the accepted quest points to the build sign");
        Loop.Post(() => SetSafeAreaInsets(new WindEngine.UI.Geometry.UiThickness(48, 20, 64, 30)));
        yield return true;
        Require(TutorialGuideCenter == sign,
            "the fitted layout preserves the relative position of the build arrow and its sign");
        Loop.Post(() => SetSafeAreaInsets(WindEngine.UI.Geometry.UiThickness.Zero));
        yield return true;
        Require(TutorialGuideCenter == sign, "the build arrow returns with the sign when the safe area clears");
        var first = CheckGuideImage(art, Capture("03-build-sign"), sign, GuideFacing.Right, true, "Build sign");
        base.OnUpdate(TimeSpan.FromMilliseconds(430)); yield return true;
        var second = CheckGuideImage(art, ReadFrame(), sign, GuideFacing.Right, true, "Build sign later");
        Require(first != second, "the original map arrow moves while the player waits");
        int beans = Game.Coins, xp = Game.Experience;
        Tile[] built = new Tile[2];
        for (int order = 0; order < built.Length; order++)
        {
            Tap(new(946,711)); base.OnUpdate(TimeSpan.FromMilliseconds(20)); yield return true;
            Require(!InManor && TutorialGuideCenter == null, "the world arrow leaves the HUD when the shop opens");
            if (order == 0)
            {
                CheckGuideImage(art, Capture("04-store-construction"), new(96,258.5f), GuideFacing.Down, true, "Construction category");
                Tap(new(304,376)); yield return true;
                CheckGuideImage(art, Capture("04a-other-category"), new(911.06f,128.12f), GuideFacing.Right, true, "Back from decorations");
                Tap(new(963,108)); yield return true;
            }
            Tap(new(96,376)); yield return true;
            if (order == 0)
                CheckGuideImage(art, Capture("05-store-fields"), new(512,238.5f), GuideFacing.Down, true, "Farm and garden category");
            Tap(new(512,356)); yield return true;
            if (order == 0)
                CheckGuideImage(art, Capture("06-store-buy-land"), new(264.5f,620.99f), GuideFacing.Down, true, "Buy the selected field");
            Tap(new(266,683)); yield return true;
            Require(EditingObject && Game.SelectedConstructionId == land && Game.Coins == beans - order*10,
                "the normal shop opened a field preview at the original price");
            var site = built[order] = new Tile[] { new(95,18), new(90,21), new(94,18), new(92,22), new(98,14) }
                .First(t => InMapView(ToScreen(t)) && Game.CanPreviewPlacement(null,t,land,false,false));
            if (PreviewTile is {} from && from != site) DragBuilding(from,site);
            Require(EditingObject && PreviewTile == site, "moved the field preview to an available tile");
            TapEditTool(0); base.OnUpdate(TimeSpan.FromMilliseconds(20)); yield return true;
            if (order == 0)
            {
                Require(EditingObject && PreviewTile != site, "the second plot can be placed without returning to the shop");
                TapEditTool(2);
                base.OnUpdate(TimeSpan.Zero);
                yield return true;
            }
            else Require(!EditingObject, "the third bed reaches the current resident limit");
            Require(Game.GetLand(site) == LandStage.Building && Game.Coins == beans - (order+1)*10 &&
                Game.QuestProgress == order && TutorialGuideCenter == null && !InMainQuestDialog,
                "the purchased field hides the guide while awaiting its resident");
            if (order == 0)
                CheckGuideImage(art, Capture("07-first-field-under-construction"), sign, GuideFacing.Right, false, "Field under construction");
            var job = Game.PlowWorkers[site];
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(job.OrderedAt+100);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            job = Game.PlowWorkers[site];
            Require(job.ArrivesAt < long.MaxValue && job.Route.Count > 0, "a resident took the new field order");
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(job.ArrivesAt);
            base.OnUpdate(TimeSpan.FromMilliseconds(50)); yield return true;
            Require(Game.GetLand(site) == LandStage.Ready && Game.QuestProgress == order+1, "only a finished field counts toward the two plots");
            if (order == 0)
            {
                Require(InManor && TutorialGuideCenter == sign && !Game.CanClaimQuest, "one field remains and the sign is highlighted again");
                CheckGuideImage(art, Capture("08-one-field-complete"), sign, GuideFacing.Right, true, "One field left");
                testTime = DateTimeOffset.FromUnixTimeMilliseconds(job.EndsAt);
                base.OnUpdate(TimeSpan.FromSeconds(1.5));
                yield return true;
            }
        }
        foreach (bool frame in AwaitDialog(1)) yield return frame;
        int beforeReward = Game.Experience;
        Require(beforeReward == xp+20 && Game.Coins == beans-20 && Game.CanClaimQuest && !Game.IsQuestCompleted(1),
            "two original field rewards are separate from the unclaimed 15 XP quest");
        var ready = Capture("09-two-fields-quest-complete");
        MatchScreenArt(ready, "QuestXp", 454,647,8);
        CheckGuideImage(art, ready, sign, GuideFacing.Right, false, "Quest one complete");
        Tap(new(893,703)); base.OnUpdate(TimeSpan.FromMilliseconds(20)); yield return true;
        Require(Game.IsQuestCompleted(1) && Game.ActiveQuestId == 2 && Game.Experience == beforeReward+15,
            "the original confirm button collected the 15 XP reward once");
        foreach (bool frame in AwaitDialog(2)) yield return frame;
        Tap(new(893,703)); base.OnUpdate(TimeSpan.FromMilliseconds(20)); yield return true;
        var last = built[^1];
        Vector2 target = ToScreen(last) + scene.BedFoot(last) - scene.Center(last) - new Vector2(0,120);
        Require(Game.GetPlot(last,testTime) == CropStage.Empty && TutorialGuideCenter is {} center &&
            Vector2.Distance(center,target) <= 1, $"quest two targets the last empty field {last} at {target}, actual {TutorialGuideCenter}");
        CheckGuideImage(art, Capture("10-quest-two-empty-field"), target, GuideFacing.Down, true, "Last available field");
        Console.WriteLine($"Fresh estate: seven prologue lines, two paid fields {built[0]} and {last}, beans {beans}->{Game.Coins}, " +
            $"XP {xp}->{beforeReward}->{Game.Experience}, quest 1 claimed and quest 2 accepted.");
    }
}
