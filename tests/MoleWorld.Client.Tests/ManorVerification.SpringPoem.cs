using WindEngine.Input;
using MoleWorld.Simulation;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifySpringPoem(bool reload, Action<int, int> touch)
    {
        void Open()
        {
            if (InMainQuestDialog) Key(KeyCode.Escape);
            Key(KeyCode.Tab); Key((KeyCode)'A'); touch(279, 394); touch(279, 459);
            Require(ActiveSpring != null, "The quest book opens the same Spring Poem activity.");
        }

        void Place(int chapter)
        {
            var score = SpringPoem.Chapters[chapter];
            Require(EditingObject && Game.SpringPendingItem == score.Item, $"Chapter {chapter} gift in manor editor.");
            int coins = Game.Coins, xp = Game.Experience;
            var cell = (from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height) let tile = new Tile(x, y)
                        where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, score.Item, false, false)
                        orderby System.Numerics.Vector2.DistanceSquared(ToScreen(tile), new(512, 450))
                        select tile).First();
            PlaceOnMap(cell, keepPlacing: true);
            Require(!EditingObject && Game.SpringPendingItem == 0 && Game.GetStructureId(cell) == score.Item &&
                Game.SpringStage == chapter + 1 && Game.Coins == coins + score.Bonus && Game.Experience == xp + score.Bonus,
                $"Commit chapter {chapter} exactly once, including both balances.");
        }

        Require(Game.SpringStarted && ActiveSpring?.Chapter == 0 && Game.SpringStage == 0, "Chapter one is available.");
        if (!reload)
        {
            Capture("spring-first");
            int shells = Game.BonusCurrency;
            touch(419, 286);
            yield return true;
            Require(ActiveSpring!.Prompt is { IsNotice: false } && Game.SpringNotes == 0, "One missing pink note prompts.");
            Capture("spring-buy");
            touch(603, 466);
            Require(Game.BonusCurrency == shells && Game.SpringNotes == 0, "Decline the quote without paying.");
            foreach (var (x, y, price) in new[] { (419,286,5), (530,297,10), (404,463,15) })
            {
                SetFixtureBalance(Game, shells: price - 1);
                touch(x, y);
                touch(440, 466);
                yield return true;
                Require(ActiveSpring?.Prompt is { IsNotice: true } && Game.SpringNotes == 0 && Game.BonusCurrency == price - 1,
                    $"Short by one shell for a {price}-shell note. Show the notice without leaving the score.");
                Capture($"spring-short-{price}");
                touch(520, 464);
                Require(ActiveSpring is { Chapter: 0, Prompt: null }, "Acknowledge shortage on the same page.");
            }
            SetFixtureBalance(Game, shells: shells);
            touch(419, 286); touch(440, 466); touch(419, 286); touch(440, 466);
            Require(Game.SpringNotes == 1 && Game.BonusCurrency == shells - 5, "One charge, even with repeated input.");
            touch(99, 193);
            yield return true;
            Capture("spring-rules");
            if (ActivityCenterSession == "spring-poem-en")
            {
                Loop.Post(() => ResizeHudWindow!(1248, 600));
                for (int i = 0; i < 90 && Viewport.PixelWidth != 1248; ++i) yield return true;
                Require(Viewport.PixelWidth == 1248 && Viewport.PixelHeight == 600, "Resize the open rules dialog.");
                yield return true;
                Capture("spring-rules-wide", presented: true);
            }
            touch(767, 278);
            base.OnUpdate(TimeSpan.FromSeconds(5.1));
            touch(512, 674);
            Require(Game.DivineRound == 1, "The first Go button opens Divination.");
            touch(512, 384);
            base.OnUpdate(TimeSpan.FromSeconds(5.1));
            touch(405, 678); ResolveOptionalDivineGift();
            yield return true;
            Require(ActivityLeaf == "Bulletin" && ActiveSpring != null && Game.DivineRound == 0 &&
                Game.CouponCount(100033) + Game.CouponCount(100034) == 1,
                "Return to the same score with one of the two divination spirits.");
            Require(Game.ClaimLeleGift(CurrentTime) && Game.CouponCount(100035) == 1, "The friend gift includes the third spirit.");
            touch(99, 193); touch(809, 368);
            yield return true;
            Require(InCouponCenter && Game.CouponOffers.Count == 11, "Second Go button reaches the three added exchanges.");
            Capture("spring-exchange");
            touch(868, 714);
            yield return true;
            Require(Game.CouponCount(100035) == 0 && Game.CouponCount(100038) == 1, "Trade the third spirit for a yellow note.");
            Capture("spring-receipt");
            touch(520, 464); touch(978, 43);
            yield return true;
            Require(ActiveSpring?.Prompt is { IsNotice: true } && Game.SpringNotes == 17 && Game.CouponCount(100038) == 0,
                "Closing exchange consumes the available yellow note, once.");
            Capture("spring-new-note");
            touch(520, 464);
            yield return true;
            Capture("spring-partial");
            yield break;
        }

        Require(Game.SpringNotes == 17 && Game.CouponCount(100038) == 0, "A new process retained two distinct note slots.");
        Capture("spring-resumed");
        int before = Game.BonusCurrency;
        foreach (var (x, y) in new[] { (534, 404), (530, 297), (306, 389) })
        {
            touch(x, y);
            Require(ActiveSpring!.Prompt != null, $"Missing note at {x},{y} is clickable.");
            touch(442, 463);
        }
        yield return true;
        Require(Game.SpringCanPlay(0) && Game.BonusCurrency == before - 25, "5+10+10 shells complete the first score.");
        Capture("spring-complete");
        touch(786, 676);
        yield return true;
        Require(PlayingStoryAsset == "SpringPoemTrack0", "WindEngine plays the first recording.");
        touch(558, 659);
        yield return true;
        Require(PlayingStoryAsset == null && Game.SpringPendingItem == 16352 && EditingObject, "Claim stops music and enters editor.");
        Capture("spring-stage-preview");
        Key(KeyCode.Escape);
        Require(Game.SpringPendingItem == 0 && Game.SpringStage == 0 && Game.SpringCanPlay(0), "Cancelled placement keeps a complete score.");
        Open(); touch(558, 659);
        yield return true;
        Place(0);
        yield return true;

        for (int chapter = 1; chapter <= 2; chapter++)
        {
            Open();
            for (int i = 0; i < chapter; i++) touch(448, 554);
            yield return true;
            Require(ActiveSpring?.Chapter == chapter && !Game.SpringCanPlay(chapter), "The next page unlocks after placement.");
            Capture($"spring-blank-{chapter}");
            var score = SpringPoem.Chapters[chapter];
            Game.AddCoupons(100036, score.Pink);
            Game.AddCoupons(100037, score.Blue);
            Game.AddCoupons(100038, score.Yellow);
            touch(99, 193); touch(809, 368);
            touch(978, 43);
            yield return true;
            Require(Game.SpringCanPlay(chapter), "Enough notes light the whole score.");
            Capture($"spring-prize-{chapter}");
            if (chapter == 1)
            {
                Key(KeyCode.Escape);
                touch(787, 676);
                yield return true;
                Require(PlayingStoryAsset == "SpringPoemTrack1", "WindEngine plays Spring.");
                Capture("spring-playing-1");
                touch(381, 553);
                yield return true;
                Require(PlayingStoryAsset == null, "Turning to a different page stops the one-shot track.");
                touch(448, 554); touch(558, 659);
            }
            else touch(518, 398);
            yield return true;
            Place(chapter);
            yield return true;
        }

        Open(); touch(448, 554); touch(448, 554); touch(558, 659); touch(786, 676);
        yield return true;
        Require(ActiveSpring?.Chapter == 2 && Game.SpringStage == 3 && !EditingObject && PlayingStoryAsset == "SpringPoemTrack2",
            "All chapters are playable after collecting every prize, with no duplicates.");
        Capture("spring-all-claimed");
        Key(KeyCode.Escape);
        yield return true;
        Require(PlayingStoryAsset == null && ActiveSpring == null, "Return to the calendar stops the third track.");
    }
}
