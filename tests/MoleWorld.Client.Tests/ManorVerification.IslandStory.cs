using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Client.Story;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{

    private IslandSave ReadStoryIsland() => ReadAccountIsland();

    private void FinishIslandStory(int chapter)
    {
        Require(InIslandStory && ReadStoryIsland().Story?.Chapter == chapter, $"Expected island chapter {chapter}.");
        for (int i = 0; i < 20 && InIslandStory && ReadStoryIsland().Story?.Chapter == chapter; i++) Key(KeyCode.Right);
        Require(ReadStoryIsland().Story?.Chapter != chapter, $"Could not finish island chapter {chapter}.");
        if (InIslandStory || ActiveIslandView?.InBranQuest != true) return;
        var offer = ReadStoryIsland();
        Require(offer.AcceptedBranQuest == 0 && offer.PendingBranReward == 0, $"Chapter {chapter} offers the next quest.");
        Tap(new(893, 703));
        Require(ReadStoryIsland().AcceptedBranQuest > 0 && !ActiveIslandView.InBranQuest, $"Accept after chapter {chapter}.");
    }

    private IEnumerable<bool> VerifyIslandStory(bool resume, Action travel)
    {
        using var art = new ManorContent(Resources);
        var journal = StoryJournal.Load(art.Data("StoryJournal"));
        var archiveBookmark = Storage!.UserData.Read("manor/story-bookmark.json") ?? [];
        if (!resume)
        {
            var map = JsonSerializer.Deserialize(art.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
            VerifyIslandStoryRules(map, journal);
            int gate = IslandStoryLevelXp(18);
            Require(Game.BeginFishing() && Game.CompleteFishing(1, gate - Game.Experience), "Island travel eligibility fixture.");
        }
        travel();
        yield return true;
        if (!resume)
        {
            Require(InIslandStory && ReadStoryIsland().Story is { Chapter: 1, Line: 0 }, "New island opens its eight-line prologue.");
            var point = new InputPoint(Viewport.Transform.LogicalToPixels(945, 718));
            void TouchAboveBuildButton()
            {
                Input.Dispatch(InputEvent.Touch(new(19,point,point,false,InputTouchState.Pressed)));
                Input.Dispatch(InputEvent.Touch(new(19,point,point,true,InputTouchState.Released)));
            }
            TouchAboveBuildButton(); yield return true;
            Require(ReadStoryIsland().Story!.Line == 0, "The first touch revealed the text without advancing.");
            // The top of the actual 1136×640 image is visible at y=64; 56 pixels are cropped on each side.
            var first = Capture("golden-island-story-opening");
            using var sky = Resources.Get<Image>(new("mole","StoryTheme_9")).Load();
            var pixels = new int[sky.Value.Width * sky.Value.Height];
            Render.GraphicsDriver.GetImageData(sky.Value, pixels);
            int matched = 0, sampled = 0;
            for (int y = 20; y < 220; y += 7)
            for (int x = 34; x < 980; x += 11)
            {
                int expected = pixels[y * sky.Value.Width + x + 56], actual = first[(y+64)*Width+x];
                if ((uint)expected >> 24 != 255) continue;
                sampled++;
                if (Enumerable.Range(0,3).All(c => Math.Abs(((actual>>(8*c))&255)-((expected>>(8*c))&255))<=8)) matched++;
            }
            Require(sampled>1500 && matched>.97*sampled, $"Original island story 9 background matched {matched}/{sampled}.");
            VerifyStoryPixels(first, "StoryFace_molele", 78, 532, false, 178);
            VerifyStoryPixels(first, "StoryFace_bulan", 844, 529, true, 175);
            TouchAboveBuildButton();
            Require(ReadStoryIsland().Story is { Chapter: 1, Line: 1 }, "Two touches reveal then advance the dialogue over the build button.");
            Key(KeyCode.Escape);
            Require(InManor && ReadStoryIsland().Story!.Line == 1, "Return to the mainland preserved the line.");
            travel();
            Require(InIslandStory && ReadStoryIsland().Story!.Line == 1, "Return flight resumed the same line.");
            Key(KeyCode.Right);
            Require(ReadStoryIsland().Story!.Line == 2, "The second process needs to resume the third line of the original prologue.");
            Console.WriteLine("D3D11 island story: verified all 23 quest triggers, fresh landing, original scene and portraits, touch advance, return and resume; saved chapter 1, line 3.");
            yield break;
        }

        Require(InIslandStory && ReadStoryIsland().Story is { Chapter: 1, Line: 2 }, "Process restart resumed the third line.");
        FinishIslandStory(1);
        Require(!InIslandStory, "Island controls open only after the original intro.");
        var arrival = ReadStoryIsland();
        Tap(new(570,164));
        for (int i = 0; i < 30; i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
        yield return true;
        Require(ActiveIslandView?.InBranQuest == true && !InIslandStory &&
            ReadStoryIsland() is { HasCollected: false, PendingBranReward: 1 } receipt &&
            receipt.Coins == arrival.Coins + 1080 && receipt.Experience == arrival.Experience + 2160,
            "House income is distinct from the pending quest payment.");
        MatchScreenArt(Capture("golden-island-bran-receipt"), "QuestXp", 454, 647, 8);
        Tap(new(893, 703));
        var paid = ReadStoryIsland();
        Require(InIslandStory && paid is { HasCollected: true, Story: { Chapter: 2, Line: 0 } } &&
            paid.Coins == arrival.Coins+1080 && paid.Experience == arrival.Experience+2760, "VIP3 first income and original quest award opened chapter two.");
        Tap(new(590,145)); yield return true;
        Capture("golden-island-story-first-quest");
        FinishIslandStory(2);
        Key(KeyCode.Escape); travel(); yield return true;
        Require(!InIslandStory && ReadStoryIsland().Coins == paid.Coins && ReadStoryIsland().Story?.LastQuestChapter == 2,
            "The return flight did not replay the chapter or pay its quest twice.");
        Key(KeyCode.Escape);

        // Isolate the late-level boundary in a separate test save. Chapter 24 is one action
        // from the real table entry, and the tested frame goes through the player window.
        var late = ReadStoryIsland();
        late.HasCollected = late.CactusQuestDone = true; late.NextQuest = 72;
        late.Story = new() { LastQuestChapter = 23 };
        InstallIslandFixture(late, IslandStoryLevelXp(30));
        travel(); FinishIslandStory(24); yield return true;
        Require(InIslandStory && ReadStoryIsland().Story?.Chapter == 25, "At level 30 finishing chapter 24 opened chapter 25.");
        Tap(new(620,145)); yield return true;
        Capture("golden-island-story-level-30");
        FinishIslandStory(25); Key(KeyCode.Escape); travel();
        Require(!InIslandStory && ReadStoryIsland().Story?.ReadLevelChapter == true, "Level chapter was not played twice.");
        Require((Storage.UserData.Read("manor/story-bookmark.json") ?? []).SequenceEqual(archiveBookmark), "Island playback altered the manual journal bookmark.");
        Console.WriteLine("D3D11 island story: touch, mainland trip, process restart, first reward, level 30, archive isolation passed.");
    }

    private static int IslandStoryLevelXp(int level)
    {
        int low=0, high=int.MaxValue;
        while (low<high)
        {
            int mid=low+(high-low)/2;
            if (ManorCatalog.Default.LevelAt(mid)<level) low=mid+1;
            else high=mid;
        }
        return low;
    }

    private static void VerifyIslandStoryRules(IslandMap map, StoryJournal journal)
    {
        var game = new GoldenIslandGame(map, null);
        var story = new GoldenIslandStory(game, journal, true);
        var progress = game.State.Story!;
        void Finish()
        {
            int chapter = progress.Chapter;
            for (int i=0; i<20 && progress.Chapter==chapter; i++) story.Key(KeyCode.Right);
            Require(progress.Chapter != chapter, "Chapter must finish within its source length.");
        }
        Finish();
        int earned = 0;
        for (int quest=1; quest<=91; quest++)
        {
            game.State.HasCollected = true;
            game.State.CactusQuestDone = quest >= 2;
            game.State.NextQuest = Math.Max(3, quest+1);
            story.Refresh();
            if (journal.FindQuest("holiday", quest)!.Rules.TryGetValue("story", out var id))
            {
                Require(progress.Chapter == int.Parse(id), $"Quest {quest} activates original chapter {id}.");
                earned++;
                Finish();
            }
            Require(!story.IsReading, "A quest without an award or a gated level chapter may not start by itself.");
        }
        Require(earned == 23 && progress.LastQuestChapter == 26 && !progress.ReadLevelChapter, "All 23 original quest triggers, chapter 8 stayed manual, level 25 remained gated.");
        var late = new GoldenIslandGame(map, game.ExportSave());
        Require(!new GoldenIslandStory(late,journal,false).IsReading, "Completed original task triggers survived a reload.");
        var legacy = new GoldenIslandGame(map, """{"HasCollected":true,"CactusQuestDone":true,"NextQuest":19}""");
        Require(!new GoldenIslandStory(legacy,journal,false).IsReading && legacy.State.Story?.LastQuestChapter == 9,
            "A pre-story island save does not replay eight earlier chapters.");
        Require(journal.Chapters.Single(c => c.Series=="holiday" && c.Id==8).Steps.Length == 4, "Untriggered chapter 8 remains in the archive.");
    }
}
