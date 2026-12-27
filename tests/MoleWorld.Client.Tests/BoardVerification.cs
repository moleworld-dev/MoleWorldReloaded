using WindEngine.Input;
using WindEngine.Audio.Playback;
using WindEngine.Graphics.Imaging;
using MoleWorld.Simulation;
using MoleWorld.Client;
using MoleWorld.Client.Bugs;
using MoleWorld.Client.CutFruit;
using MoleWorld.Client.Mining;
using MoleWorld.Client.Plow;
using MoleWorld.Client.WashRoom;
using WindEngine;
using WindEngine.Resources;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private void PrepareArcadeBoardEstate(int? experience = null)
    {
        using var content = new ManorContent(Resources);
        var map = ManorScene.Load(content.Data("Manor_home")).Map;
        var homes = new[] { new Tile(94,9),new Tile(84,12),new Tile(86,15) };
        var rooms = homes.Select((site,index) => new InitialEstateObject(site,
            ManorCatalog.Default.Items.First(i => i.Field("game_id")==index+2).Id,0,4,0)).ToArray();
        var farm = FarmGame.CreateEstate(map, CurrentTime, rooms);
        if (experience.HasValue) SetFixtureBalance(farm, experience: experience);
        Storage!.UserData.Write("manor/home.bin", farm.Save());
    }

    private IEnumerable<bool> VerifyBoards()
    {
        VerifyStageGates();
        void ChooseGame(bool bugs)
        {
            OpenGamesFromService();
            Tap(bugs ? new(360,632) : new(650,632));
        }
        void Tick(double seconds) => base.OnUpdate(TimeSpan.FromSeconds(seconds));
        foreach (bool bugs in new[] { true, false })
        {
            ChooseGame(bugs);
            Key(KeyCode.Return);
            Tick(.016);
            Require(!Game.BugsPending && !Game.MiningPending, "Locked game started a round.");
            yield return true;
            Capture(bugs ? "arcade-2-locked" : "arcade-3-locked");
            Tap(new(200,535));
            Tick(.016);
            Require(WorkshopBoard<ArcadeBoard>().IsChoosing,"A touch on the locked first cell remains in the selector.");
            Key(KeyCode.Escape);
            Tick(.016);
            Require(InManor, "Leaving locked selector did not return to the manor.");
        }
        Require(Game.BeginFishing() && Game.CompleteFishing(0, 400000) && Game.Level >= 17, "level fixture");
        Tick(.016);
        while (DisplayedManorLevel.HasValue) { Key(KeyCode.Return); Tick(.016); }
        VerifyOriginalBugHits();
        foreach (bool frame in VerifyKitchenStages(false)) yield return frame;
        ChooseGame(false);
        Key(KeyCode.Return);
        Tick(.016);
        Require(Game.MiningPending, "Mining did not start.");
        yield return true;
        Capture("mining");
        int beforeCount = Game.TotalMining, beforeXp = Game.Experience, beforeCoins = Game.Coins;
        // Sample overlapping 140-pixel strike areas inside the original iPad ore rectangle.
        foreach (int y in new[] {370,475,555})
            foreach (int x in new[] {200,320,440,560})
                for (int i = 0; i < 14; i++)
                {
                    Tap(new(x,y));
                    Tick(.315);
                }
        var mine=WorkshopBoard<MiningGame>();
        for(int i=0;i<65 && !mine.IsResult;i++) Tick(1);
        Require(mine.IsResult && Game.MiningPending,"Mined minerals are waiting in the reward window.");
        yield return true;
        Capture("mining-result");
        Key(KeyCode.Return);
        Tick(.016);
        Require(Game.TotalMining > beforeCount && Game.Experience + Game.Coins > beforeXp + beforeCoins,
            "Mining did not pay for collected minerals.");
        Require(!Game.CompleteMining(1, 1, 1, 1), "Mining result could be claimed twice.");
        Require(InManor, "Mining result did not close.");
        foreach (bool bugs in new[] { true, false })
        {
            ChooseGame(bugs);
            Key(KeyCode.Return);
            Tick(.016);
            int xp = Game.Experience, coins = Game.Coins;
            Key(KeyCode.Escape);
            Tick(.016);
            Tap(new(592,459));
            Tick(.016);
            Require(InManor && !Game.BugsPending && !Game.MiningPending && xp == Game.Experience && coins == Game.Coins,
                "Early exit incorrectly rewarded an empty round.");
        }
        foreach (bool frame in VerifyPlowAndDivine()) yield return frame;
        foreach (bool frame in ResizeWidescreenClient(ClassicWindowWidth)) yield return frame;
        foreach (bool frame in VerifyWashRoom()) yield return frame;
        var saved = Storage!.UserData.Read("manor/home.bin");
        Require(saved != null && FarmGame.TryLoad(Game.Map, saved, CurrentTime, out var loaded) &&
            !loaded.BugsPending && !loaded.MiningPending && loaded.TotalBugs == Game.TotalBugs &&
            loaded.TotalMining == Game.TotalMining && loaded.Coins == Game.Coins && loaded.Experience == Game.Experience,
            "Board rewards did not survive reloading the actual manor save.");
        Console.WriteLine("D3D11: both gates, four insect rounds, mining, early exits, one-time settlement and saved rewards passed.");
    }

    private void VerifyStageGates()
    {
        static void VerifyTimer(string game, int duration, Action<double> advance, Action pause,
            Func<double> remaining, Func<bool> ended, List<int> sounds)
        {
            Require(remaining() == duration, $"{game} starts with its full countdown");
            for (int i = 0; i < duration - 1; i++) advance(1);
            Require(remaining() == 1 && !ended() && sounds.Count(s => s == 64) == 6, $"{game} warns once at 6 through 1");
            pause();
            advance(1);
            Require(remaining() == 1 && !ended(), $"{game} can pause on the final second");
            pause();
            advance(.999);
            Require(!ended() && !sounds.Contains(65), $"{game} does not settle one millisecond early");
            advance(.001);
            advance(1);
            Require(ended() && remaining() == 0 && sounds.Count(s => s == 65) == 1, $"{game} ends exactly once on the timer tick");
        }

        var adjusted = new ArcadeCountdown(5);
        var effects = new List<int>();
        for (int i = 0; i < 30; i++) adjusted.Advance(1d / 60, effects.Add);
        adjusted.Adjust(-5);
        Require(adjusted.SecondsLeft == 0 && adjusted.Displayed == 5 && effects.Count == 0, "a bomb adjusts the live counter before refreshing the label");
        for (int i = 0; i < 29; i++) Require(!adjusted.Advance(1d / 60, effects.Add), "bomb leaves the rest of that second playable");
        Require(adjusted.Advance(1d / 60, effects.Add) && adjusted.Displayed == 0 && effects.SequenceEqual(new[] { 65 }),
            "a bomb can only end the round at the next scheduled tick");
        using (var data = Resources.Get<BinaryResource>(new("mole", "CutFruit_data")).Load())
        using (var image = Resources.Get<Image>(new("mole", "CutFruit_sheet")).Load())
        using (var stream = new MemoryStream(data.Value.Bytes.ToArray()))
        {
            var fruit = CutFruitGame.Load(stream, image.Value, seed: 1, manorLevel: 3);
            effects.Clear();
            fruit.Sound += effects.Add;
            fruit.Confirm();
            VerifyTimer("CutFruit", 30, fruit.Update, fruit.Back, () => fruit.SecondsLeft, () => fruit.IsResult, effects);
        }
        foreach (bool bugs in new[] { true, false })
        {
            string key = bugs ? "Bugs" : "Mining";
            using var json = Resources.Get<BinaryResource>(new("mole", key + "_data")).Load();
            using var image = Resources.Get<Image>(new("mole", key + "_sheet")).Load();
            byte[] data = json.Value.Bytes.ToArray();
            for (int i = 0; i < 4; i++)
            {
                int gate = (bugs ? 4 : 11) + i * 2;
                foreach (int level in new[] { gate - 1, gate })
                {
                    using var stream = new MemoryStream(data);
                    ArcadeBoard game = bugs ? BugGame.Load(stream, image.Value, seed: 1, manorLevel: level)
                        : MiningGame.Load(stream, image.Value, seed: 1, manorLevel: level);
                    game.ChooseRelative(i);
                    game.Confirm();
                    Require(game.StageNumber == i + 1 && game.HasPlayed == (level == gate),
                        $"{key} stage {i + 1} accepted the wrong manor level {level}.");
                    if (game.HasPlayed && (i == 0 || bugs && i == 3))
                    {
                        effects.Clear();
                        game.Sound += effects.Add;
                        VerifyTimer(key, bugs ? i == 3 ? 60 : 50 : 59, game.Update, game.Back,
                            () => game.SecondsLeft, () => game.IsResult, effects);
                    }
                }
            }
        }
        using var plowJson = Resources.Get<BinaryResource>(new("mole","Plow_data")).Load();
        using var plowImage = Resources.Get<Image>(new("mole","Plow_sheet")).Load();
        for (int stage=1;stage<=4;stage++)
            for (int level=5+3*stage;level<=6+3*stage;level++)
            {
                using var stream = new MemoryStream(plowJson.Value.Bytes.ToArray());
                var plow = PlowGame.Load(stream,plowImage.Value,seed:stage,manorLevel:level);
                plow.ChooseRelative(stage-1);
                plow.Confirm();
                Require(plow.HasPlayed == (level == 6+3*stage),"Wrong engineering house level gate.");
                if (stage == 1 && plow.HasPlayed)
                {
                    effects.Clear();
                    plow.Sound += effects.Add;
                    VerifyTimer("Plow", 50, plow.Update, plow.Back, () => plow.SecondsLeft, () => plow.IsResult, effects);
                }
            }
        Console.WriteLine("D3D11 arcade timers passed at 30, 50, 59 and 60 seconds, including pause, warning sounds and the bomb expiry tick.");
    }

    private IEnumerable<bool> VerifyPlowAndDivine()
    {
        void Tick(double sec) => base.OnUpdate(TimeSpan.FromSeconds(sec));
        void OpenSecondPageGame(int x)
        {
            OpenGamesFromService();
            Tap(new(576,214));
            Tap(new(x,410));
        }
        int xp=Game.Experience, count=Game.TotalPlow;
        OpenSecondPageGame(360);
        Key(KeyCode.Return);
        Tick(.02);
        Require(Game.PlowPending,"Engineering house stage failed to start.");
        yield return true;
        var opening = Capture("plow");
        VerifyWorkshopSprite(opening,"Plow","timeleft1",64,459);
        VerifyWorkshopSprite(opening,"Plow","clock_3",130,284);
        VerifyWorkshopSprite(opening,"Plow","clock_0",130,344);
        VerifyWorkshopSprite(opening,"Plow","clock_5",93,489);
        VerifyWorkshopSprite(opening,"Plow","clock_0",117,489);
        // The initial sprite is molehit6, facing forward with its centre 33 left and 30 above the first tile.
        VerifyWorkshopSprite(opening,"Plow","molehit6",315-18,485-40);
        Tap(new(500,515));
        Tap(new(348,515));
        Tick(.60);
        Tap(new(348,515)); // Already driven.
        for (int i=1;i<6;i++) { Tap(new(348+76*i,515)); Tick(.60); }
        var plow=WorkshopBoard<PlowGame>();
        for(int i=0;i<65 && !plow.IsResult;i++) Tick(1);
        Require(plow.IsResult && Game.PlowPending,"The engineering room presents its reward first.");
        Key(KeyCode.Return);
        Tick(.02);
        Require(Game.TotalPlow == count+6 && Game.Experience == xp+60 && !Game.CompletePlow(6,60,0,1),
            "The six-stake route, invalid taps, or original XP calculation failed.");
        Require(InManor,"Stake result did not return to the manor.");

        foreach (bool frame in VerifyDivine()) yield return frame;
    }

    internal bool DivineSession { get; init; }
    internal bool DivineCaptureSession { get; init; }
    internal bool WashRoomSession { get; init; }

    private IEnumerable<bool> VerifyDivine()
    {
        void Tick(double seconds) => base.OnUpdate(TimeSpan.FromSeconds(seconds));
        void FinishReveal()
        {
            Require(DivineIsAnimating, "Touching the crystal must start a reveal.");
            Tick(5.1);
            Require(!DivineIsAnimating, "Reveal controls must unlock when the motion finishes.");
        }

        void OpenDivineFromService()
        {
            OpenGamesFromService();
            Tap(new(576,214));
            Tap(new(650,410));
        }

        SetFixtureBalance(Game, shells: Math.Max(250, Game.BonusCurrency));
        OpenDivineFromService();
        Require(Game.IsDailyDivineFree(CurrentTime),"First fortune of the day should be free.");
        Tap(new(512,674));
        Key(KeyCode.Escape);
        Require(!InManor && Game.DivineRound == 0, "The introduction must block starting or leaving during its display.");
        yield return true;
        Capture("divine-guide");
        Tick(5.1);
        yield return true;
        var entryScreen = Capture("divine");
        MatchScreenArt(entryScreen, "DivineFree", 365, 630, 9);
        MatchScreenArt(entryScreen, "DivineInstructions", 204, 179, 8);
        Tap(new(512,674));
        Require(Game.DivineRound == 1 && !Game.IsDailyDivineFree(CurrentTime),"Free draw was not consumed.");
        if (DivineCaptureSession)
        {
            // Render actual game frames with a fixed simulation step for the review clip.
            frameClockPaused = true;
            for (int frame = 0; frame < 84; frame++)
            {
                if (frame == 12) Tap(new(512,384));
                Tick(1d / 12);
                yield return true;
                Capture($"frame-{frame:D3}");
            }
            frameClockPaused = false;
            Require(!DivineIsAnimating && Game.DivineRound == 1, "The recording ends at the reward choice.");
            yield break;
        }
        int first = Game.DivineRewardId;
        yield return true;
        Capture("divine-touch");
        Tap(new(508,474));
        Require(DivineIsAnimating, "The crystal must animate before presenting the first reward.");
        long revealingRevision = Game.Revision;
        Tick(.22);
        Tap(new(508,474));
        Tap(new(359,680));
        Tap(new(670,675));
        Tap(new(905,52));
        Key(KeyCode.Return);
        Key(KeyCode.Escape);
        Require(DivineIsAnimating && !DivinePrizeInCrystal && !InManor && Game.Revision == revealingRevision && Game.DivineRound == 1 &&
            Game.DivineRewardId == first, "Repeated pointer and keyboard input must leave an in-progress reveal intact.");
        yield return true;
        Capture("divine-reveal-rotation");
        Tick(4);
        Require(DivineIsAnimating && DivinePrizeInCrystal, "The reward must appear in the crystal before the controls unlock.");
        yield return true;
        Capture("divine-reveal-crystal");
        Tap(new(359,680));
        Require(DivineIsAnimating && Game.DivineRound == 1 && Game.DivineRewardId == first,
            "The reward cannot be claimed as soon as it appears in the crystal.");
        Tick(.85);
        Require(!DivineIsAnimating && !DivinePrizeInCrystal, "The reward controls must be available after the five-second reveal.");
        yield return true;
        MatchScreenArt(Capture("divine-reveal-prize"), "DivineKeepAll", 283, 668, 9);
        Key(KeyCode.Escape);
        yield return true;
        Capture("divine-exit");
        Key(KeyCode.Escape);
        Require(Game.DivineRound == 1 && !InManor, "Canceling the exit must keep the round open.");
        Key(KeyCode.Escape);
        Tap(new(603,464));
        Require(!InManor, "The negative answer returns to the current draw.");
        byte[]? pending = Storage!.UserData.Read("manor/home.bin");
        Require(pending != null && FarmGame.TryLoad(Game.Map, pending, CurrentTime, out var saved) &&
            saved.DivineRound == 1 && saved.DivineRewardId == first && !saved.IsDailyDivineFree(CurrentTime),
            "An interrupted draw must survive reloading the actual save.");
        Require(Game.DivineRound == 1 && Game.DivineRewardId == first,"Returning to a paid fortune changed its result.");
        for (int round=2;round<=5;round++)
        {
            if (round == 5)
            {
                Key(KeyCode.Right);
                Key(KeyCode.Return);
                Key(KeyCode.Return);
            }
            else
            {
                Tap(new(670,675));
                Tap(new(508,474));
            }
            FinishReveal();
            for (int tries = 0; Game.DivineBlocked && tries < 32; tries++)
            {
                Tap(new(670,675));
                Tap(new(508,474));
                FinishReveal();
            }
            Require(Game.DivineRound==round && Game.DivineRewardIds.Count==round && Game.DivineRewardIds[0]==first,
                "Continuing did not preserve the prior crystal rewards.");
        }
        yield return true;
        Capture("divine-rewards");
        var rewards=Game.DivineRewards.ToArray();
        int Amount(int id) => rewards.Where(reward => reward.Id == id).Sum(reward => reward.Count);
        int coins=Game.Coins, earned=Game.Experience, shells=Game.BonusCurrency, tickets=Game.RewardTickets;
        Key(KeyCode.Return);
        foreach (var reward in rewards.Reverse().Where(p => p.Id > 1000))
        {
            Require(EditingObject && Game.PendingDivineItem == reward.Id, "Map gift order is newest draw first.");
            Key(KeyCode.Escape); Tap(new(440, 464));
        }
        Require(Game.DivineRound==0 && !Game.ClaimDivine() &&
            Game.Coins==coins+Amount(701) && Game.Experience==earned+Amount(702) &&
            Game.BonusCurrency==shells+Amount(704) && Game.RewardTickets==tickets+Amount(705),
            "Claiming the crystal rewards did not pay the exact five-prize inventory once.");
        Require(InManor && !EditingObject && Game.PendingDivineItem == 0,"Fortune settlement failed to return to the manor.");

        if (InCampaign) Key(KeyCode.Escape);
        while (DisplayedManorLevel.HasValue) Key(KeyCode.Return);
        SetFixtureBalance(Game, shells: 10);
        OpenDivineFromService();
        tickets = Game.RewardTickets;
        Tap(new(512,674));
        Require(Game.DivineRound == 1 && Game.RewardTickets == Math.Max(0, tickets - 1) &&
            Game.BonusCurrency == (tickets > 0 ? 10 : 9), "A paid entry consumes one ticket before spending shells.");
        coins = Game.Coins;
        earned = Game.Experience;
        tickets = Game.RewardTickets;
        shells = Game.BonusCurrency;
        Tap(new(905,52));
        Tap(new(440,464));
        Require(InManor && Game.DivineRound == 0 && Game.DivineRewardIds.Count == 0 && !Game.ClaimDivine() &&
            Game.Coins == coins && Game.Experience == earned && Game.RewardTickets == tickets && Game.BonusCurrency == shells,
            "Discarding clears pending prizes without claiming or refunding the paid entry.");
        byte[]? abandoned = Storage.UserData.Read("manor/home.bin");
        Require(abandoned != null && FarmGame.TryLoad(Game.Map, abandoned, CurrentTime, out var savedExit) &&
            savedExit.DivineRound == 0 && savedExit.RewardTickets == tickets && savedExit.BonusCurrency == shells,
            "Discard and entry payment must survive reloading the actual save.");

        const int decoration = 14807; // First-round candy wind chime.
        int inStock = Game.StoredCount(decoration);
        OpenDivineFromService();
        Require(Game.BeginDivine(CurrentTime, new DivineWindowRoll(5)) && Game.ContinueDivine(new DivineWindowRoll(40)) &&
            Game.DivineBlocked, "second-round failure fixture with one decoration");
        Tick(.02);
        Tap(new(508,474));
        Tick(4.2);
        Require(DivineIsAnimating, "A missed fortune must also hold recovery actions until the reveal finishes.");
        yield return true;
        Capture("divine-reveal-miss");
        FinishReveal();
        yield return true;
        Capture("divine-recovery");
        int retryBalance = Game.BonusCurrency;
        SetFixtureBalance(Game, shells: 0);
        Tap(new(670,675)); yield return true;
        Capture("divine-retry-shortage");
        Tap(new(359,680));
        Require(Game.DivineBlocked && Game.DivineConsolation == null && Game.BonusCurrency == 0,
            "A shortage notice keeps the failed draw and blocks the recovery buttons.");
        Tap(new(521,464));
        SetFixtureBalance(Game, shells: retryBalance);
        coins = Game.Coins;
        earned = Game.Experience;
        tickets = Game.RewardTickets;
        shells = Game.BonusCurrency;
        Tap(new(359,680));
        Require(!DivineIsAnimating && Game.DivineConsolation is { Id: decoration, Count: 1 } &&
            Game.StoredCount(decoration) == inStock && Game.DivineRound == 2,
            "The earlier gift must be selected immediately and remain unclaimed.");
        byte[]? chosen = Storage.UserData.Read("manor/home.bin");
        Require(chosen != null && FarmGame.TryLoad(Game.Map, chosen, CurrentTime, out var savedChoice) &&
            savedChoice.DivineBlocked && savedChoice.DivineConsolation == Game.DivineConsolation,
            "chosen gift remains fixed in the saved failed round");
        yield return true;
        Capture("divine-consolation-draw");
        Key(KeyCode.Escape);
        Tap(new(603,464));
        Require(!InManor, "Declining a discard keeps the selected consolation.");
        Require(Game.DivineConsolation is { Id: decoration, Count: 1 } && Game.StoredCount(decoration) == inStock,
            "Do not reroll a selected gift before settlement.");
        Tap(new(359,680));
        Require(Game.StoredCount(decoration) == inStock && Game.PendingDivineItem == decoration && Game.DivineRound == 0 &&
            Game.Coins == coins && Game.Experience == earned && Game.RewardTickets == tickets && Game.BonusCurrency == shells,
            "Claiming must add exactly the selected decoration without changing currency balances.");
        yield return true;
        Require(InManor && EditingObject, "the consolation enters the normal map editor directly");
        Tile DestinationFor(int id) => (from y in Enumerable.Range(0, Game.Map.Height)
                           from x in Enumerable.Range(0, Game.Map.Width)
                           let tile = new Tile(x, y)
                           where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, id, false, false)
                           orderby Vector2.DistanceSquared(ToScreen(tile), new(512, 450))
                           select tile).First();
        Tile destination = DestinationFor(decoration);
        PlaceOnMap(destination);
        yield return true;
        Require(Game.GetStructureId(destination) == decoration && Game.StoredCount(decoration) == inStock,
            $"placing keeps existing stock intact, target {destination}, actual {Game.GetStructureId(destination)}, " +
            $"stock {Game.StoredCount(decoration)}/{inStock}, editing {EditingObject}, {Game.Status}");
        byte[]? placed = Storage.UserData.Read("manor/home.bin");
        Require(placed != null && FarmGame.TryLoad(Game.Map, placed, CurrentTime, out var savedPlaced) &&
            savedPlaced.GetStructureId(destination) == decoration && savedPlaced.StoredCount(decoration) == inStock,
            "the actual save restores the placed object without a second copy in the warehouse");
        using var art = new ManorContent(Resources);
        var manor = ManorScene.Load(art.Data("Manor_home"));
        Vector2 foot = ToScreen(destination) + manor.BedFoot(destination) - manor.Center(destination);
        var origin = new Vector2(MathF.Round(foot.X - 36.5f) + 29, MathF.Round(foot.Y - 105) + 105);
        var still = Capture("divine-decoration-placed");
        MatchActorFrame(art, still, origin, "Scenery_divine_animal_data", "Scenery_divine_animal", [0]);
        int windChanges = 0;
        for (int step = 0; step < 5 && windChanges < 30; step++)
        {
            Tick(.23); yield return true;
            var moving = ReadFrame();
            windChanges = Changed(still, moving, new((int)origin.X - 29, (int)origin.Y - 105, 73, 105));
            if (windChanges >= 30)
                MatchActorFrame(art, moving, origin, "Scenery_divine_animal_data", "Scenery_divine_animal", [0]);
        }
        Require(windChanges >= 30, "the placed wind chime animates on the manor map");

        // With three decorations, confirm two consecutively and explicitly decline the final copy.
        const int bird = 14804, thirdGift = 18109;
        int birds = Game.StoredCount(bird), chimes = Game.StoredCount(decoration), figures = Game.StoredCount(thirdGift);
        Require(Game.BeginDivine(CurrentTime, new DivineWindowRoll(5)) && Game.ContinueDivine(new DivineWindowRoll(15)) &&
            Game.ContinueDivine(new DivineWindowRoll(0)), "draw three different decorations through the classic pools");
        OpenDivineFromService();
        Tap(new(359, 680)); yield return true;
        Require(Game.PendingDivineItem == thirdGift && EditingObject, "Keep All immediately presents the third gift.");
        Tile figureSite = DestinationFor(thirdGift);
        PlaceOnMap(figureSite, keepPlacing: true); yield return true;
        Require(Game.GetStructureId(figureSite) == thirdGift && EditingObject, "next decoration appears after the third-round figure");
        Tile birdSite = DestinationFor(bird);
        PlaceOnMap(birdSite, keepPlacing: true); yield return true;
        Require(Game.GetStructureId(birdSite) == bird && EditingObject, "the second-round bird is placed and the first-round chime is still pending");
        Key(KeyCode.Escape); yield return true;
        Capture("divine-discard-warning");
        Tap(new(603, 464)); yield return true;
        Require(EditingObject && Game.PendingDivineItem == decoration && Game.StoredCount(decoration) == chimes,
            "decline discard and keep editing the same prize");
        TapEditTool(2); Tap(new(440, 464)); yield return true;
        Require(!EditingObject && Game.StoredCount(bird) == birds && Game.StoredCount(thirdGift) == figures &&
            Game.StoredCount(decoration) == chimes && Game.PendingDivineItem == 0, "confirming discard consumes only the outstanding chime");
        OpenDivineFromService();
        foreach (bool frame in ResizeWidescreenClient(WideWindowWidth)) yield return frame;
        CaptureWidescreenClient("divine-classic-wide");
        Tap(new(512, 674)); yield return true;
        Require(Game.DivineRound == 1 && !DivineIsAnimating, "the central entry button remains aligned on a wide screen");
        Tap(new(512, 384));
        Require(DivineIsAnimating, "the wide crystal uses the same coordinates for drawing and touch");
        FinishReveal(); yield return true;
        int right = (int)Math.Floor(Viewport.LogicalBounds.X + Viewport.LogicalBounds.Width);
        Tap(new(right - 94, 50)); yield return true;
        Tap(new(440,464)); yield return true;
        Require(InManor && Game.DivineRound == 0, "the wide-screen return arrow requires explicit abandonment");
        Console.WriteLine($"Wind chime at {destination}: {windChanges} changed pixels. Three prizes, two placed in reverse order and one explicitly declined.");
        Console.WriteLine("D3D11: crystal reveal, input lock, free and paid entry, interrupted session recovery, five rounds, discard, consolation selection/reload and map placement passed.");
    }

    private sealed class DivineWindowRoll(int value) : Random
    {
        public override int Next(int maxValue) => value;
    }

    internal override int? WashRoomRoundSeed => WashRoomSession || boardSession || islandSession == "island-catalog" ? 2 : null;

    private IEnumerable<bool> VerifyWashRoom()
    {
        void Tick(double s) => base.OnUpdate(TimeSpan.FromSeconds(s));
        OpenGamesFromService();
        Tap(new(576,214));
        Tap(new(360,632));
        yield return true;
        Capture("washroom-guide");
        var bath = ActiveWashRoom ?? throw new InvalidOperationException("The games menu did not open the washroom guide.");
        using var bathMusic = Resources.Get<MusicTrack>(new("mole", "WashRoomTheme")).Load();
        using var guideMusic = Resources.Get<MusicTrack>(new("mole", "FruitSound45")).Load();
        Require(guideMusic.Value.IsPlaying && !bathMusic.Value.IsPlaying, "guide plays track 45 and waits for start");
        foreach (bool frame in ResizeWidescreenClient(WideWindowWidth)) yield return frame;
        int viewportRight = (int)Math.Floor(Viewport.LogicalBounds.X + Viewport.LogicalBounds.Width);
        Tap(new(895,303)); yield return true;
        Require(bath.ShowingRecords && !Game.WashRoomPending, "the medal tab opens the records before starting");
        CaptureWidescreenClient("washroom-records-wide");
        Key(KeyCode.Left);
        Require(!bath.ShowingRecords, "left returns to the illustrated instructions");
        Tap(new(902,629));
        Tick(.1);
        Require(!guideMusic.Value.IsPlaying && bathMusic.Value.IsPlaying, "starting the round replaces track 45 with GAME_801");
        Require(Game.WashRoomPending,"Washroom start did not create a pending round.");
        Tap(new(1024-viewportRight+38,38)); yield return true;
        double stoppedAt = bath.Elapsed;
        Tick(1);
        Require(bath.IsPaused && bath.Elapsed == stoppedAt && Game.WashRoomPending, "left-wing pause freezes the round");
        CaptureWidescreenClient("washroom-pause");
        Tap(new(432,459));
        Require(!bath.IsPaused, "continue returns to the same round");
        if (new Random(2).NextDouble() > .5) Tap(new(viewportRight - 15, 447));
        else Tap(new(1024 - viewportRight + 15, 447));
        Tick(1);
        yield return true;
        CaptureWidescreenClient("washroom");
        for (int i = 0; i < 1200 && !bath.ShowingMistake; i++) Tick(1d / 60);
        Require(bath.ShowingMistake && bath.People > 0, "wrong door starts the flight before the round settles");
        Tick(.24);
        yield return true;
        CaptureWidescreenClient("washroom-flight");
        Require(Game.WashRoomPending, "the flight precedes payout");
        Tick(1);
        Tick(1);
        Tick(1);
        yield return true;
        Require(bath.IsResult && bath.People > 0 && !bathMusic.Value.IsPlaying && Game.WashRoomRecords.Contains(bath.People),
            "ranked result stops the round music and saves the local record");
        Require(FarmGame.TryLoad(Game.Map, Storage!.UserData.Read("manor/home.bin")!, CurrentTime, out var savedBath) &&
            savedBath.WashRoomRecords.SequenceEqual(Game.WashRoomRecords) && !savedBath.WashRoomPending,
            "the paid round and the three best scores agree after loading the stored estate");
        CaptureWidescreenClient("washroom-reward");
        Require(!Game.WashRoomPending && !Game.CompleteWashRoom(1,5,2,1),"Wrong room did not settle exactly once.");
        Tap(new(viewportRight-71,732));
        Tick(.02);
        yield return true;
        Require(InManor && !bathMusic.Value.IsPlaying && PlayingVillageAsset != null,
            $"closing the washroom stops GAME_801 and resumes the manor score (manor {InManor}, washroom open {ActiveWashRoom != null}, track {PlayingVillageAsset})");

        var balances = (Game.Coins, Game.Experience, Game.TotalWashRoom);
        Key((KeyCode)'G');
        Tap(new(576,214));
        Tap(new(360,632));
        Tap(new(895,303)); yield return true;
        Require(ActiveWashRoom?.ShowingRecords == true, "reopening the records from the manor");
        CaptureWidescreenClient("washroom-records-after-score");
        Key(KeyCode.Return); Tick(.1);
        Key(KeyCode.Escape); Key(KeyCode.Right); Key(KeyCode.Return); Tick(.02);
        Require(InManor && !Game.WashRoomPending && balances == (Game.Coins, Game.Experience, Game.TotalWashRoom) &&
            savedBath.WashRoomRecords.SequenceEqual(Game.WashRoomRecords), "keyboard pause exit preserves earnings and records");

        var leftBend = new WashRoomGame.Visitor(false, -1, 155);
        var rightBend = new WashRoomGame.Visitor(true, 1, 373);
        var straight = new WashRoomGame.Visitor(false, 0, 155);
        leftBend.Walk(1f / 60, false);
        rightBend.Walk(1f / 60, true);
        straight.Walk(1f / 60, false);
        Require(Math.Abs(leftBend.X - 392.4f) < 1 && Math.Abs(rightBend.X - 691.45f) < 1 &&
            straight.X == 512 && leftBend.Y < straight.Y, "two distinct curved routes and the faster straight approach");
        foreach (bool right in new[] { false, true })
        {
            var visitor = new WashRoomGame.Visitor(right, 0, 568);
            visitor.Walk(1f / 60, right);
            for (int frame = 0; frame < 180 && !visitor.Walk(1f / 60, !right); frame++) { }
            Require(visitor.Right == right && (right ? visitor.X >= 960 : visitor.X <= 80) &&
                visitor.Y is > 427 and < 450, "a late turn cannot redirect the guest from the chosen doorway");
        }
        using var json=Resources.Get<BinaryResource>(new("mole","Washroom_data")).Load();
        using var image=Resources.Get<Image>(new("mole","Washroom_sheet")).Load();
        using var stream=new MemoryStream(json.Value.Bytes.ToArray());
        const int seed=2;
        var round=WashRoomGame.Load(stream,image.Value,[],seed:seed);
        var sounds=new List<int>();
        round.Sound+=sounds.Add;
        round.Confirm();
        // Follow the first visitor, then hold that direction until the opposite kind arrives.
        round.Direct(new Random(seed).NextDouble()>.5);
        for(int i=0;i<60 && !round.IsResult;i++) round.Update(1);
        Require(round.IsResult && round.ClearedStage==1 && round.People>0 && round.RewardXp==5*round.People &&
            round.RewardCoins==2*round.People && sounds.Any(s=>s is 152 or 153) && sounds.Contains(154) && sounds.Contains(155),
            "Seeded washroom directions, success/failure sounds, stars or initial reward tier differ.");
        stream.Position = 0;
        var zero = WashRoomGame.Load(stream, image.Value, [], seed);
        zero.Confirm();
        zero.Direct(new Random(seed).NextDouble() <= .5);
        for (int i = 0; i < 20 && !zero.IsResult; i++) zero.Update(1);
        Require(zero.IsResult && zero.People == 0 && zero.ResultRating == 0 &&
            zero.Controls(new(0, 0, 1024, 768)).Single().Label == "关闭", "zero score only offers the close button");
        zero.Confirm();
        Require(zero.IsResult, "confirm has no effect on a zero score");
        zero.Back();
        Require(zero.IsClosed, "close dismisses a zero score");
        Console.WriteLine("D3D11: illustrated guide, record tabs, guide/round/manor music, widescreen input, pause/resume/exit, three routes, direction lock, both doors, positive and zero-score results, single payout and saved ranking passed.");
    }
}
