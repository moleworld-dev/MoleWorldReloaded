using WindEngine.Input;
using WindEngine.Audio.Playback;
using MoleWorld.Client;
using MoleWorld.Simulation;
using System.Text.Json;
using System.Reflection;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool StoreSession { get; init; }
    internal bool StoreLockSession { get; init; }
    internal string? StoreStockSession { get; init; }
    internal Action<int, int>? ResizeStoreWindow { get; init; }

    private static void VerifyRetailPlacementRules(DateTimeOffset now)
    {
        // Supply the original prerequisites for the flower beds, candy, fireworks and mining pick.
        InitialEstateObject[] initial = [new(new(10,15), 6013, 0, 0, 0), new(new(30,15), 6010, 0, 0, 0),
            new(new(50,15), 14973, 0, 0, 0), new(new(70,15), 6004, 0, 0, 0)];
        var map = new FarmMap(110, 65, new(1, 1), initial.Select(o => o.Site));
        FarmGame NewEstate()
        {
            var farm = FarmGame.CreateEstate(map, now, initial);
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(farm, 386);
            SetFixtureBalance(farm, experience: 151_689_441);
            farm.UpdateAchievements(0);
            SetFixtureBalance(farm, coins: 300_000_000, shells: 100_000);
            return farm;
        }

        var full = NewEstate();
        var items = Enumerable.Range(5, 12).SelectMany(group => ManorStore.Merchandise(full, group)).ToArray();
        Require(items.Select(item => item.Id).Distinct().Count() == items.Length, "No duplicate products across the twelve retail shelves");
        Tile first = new(38, 40), second = new(65, 40);
        int immediate = 0, repeated = 0;
        foreach (var item in items)
        {
            int id = item.Id, price = item.CostGold;
            if (item.Type is 19 or 20 or 27 or 28 || id is 14172 or 14182 || item.Field("rest_place") == 2)
            {
                immediate++;
                Require(!full.CanSelectConstruction(id) && !full.CanBuyAnother(id), $"{id} bypasses map placement");
                continue;
            }

            // VillageMenuLayer.canBuyMultiple: with a funded account and three idle residents.
            bool repeat = id switch
            {
                1001 or 2001 or 1010 or >= 17101 and <= 17104 => true,
                17110 or >= 14953 and <= 14955 => false,
                _ => item.BuildSeconds <= 1 && item.Field("need_farmer_to_build") == 0 &&
                    item.Field("limit_count") == 0 && item.CostVipGold == 0
            };
            Require(full.CanSelectConstruction(id) && full.CanBuyAnother(id) == repeat, $"Check repeat rule for {id}");
            if (!repeat) continue;

            var game = NewEstate();
            SetFixtureBalance(game, coins: price - 1);
            Require(price > 0 && !game.CanBuyAnother(id), $"{id} stops one bean short");
            SetFixtureBalance(game, coins: 2 * price);
            Require(game.SelectConstruction(id) && game.PlaceConstruction(first, now, fromStore: true) &&
                game.Coins == price && game.CanBuyAnother(id), $"{id} allows a second unit at the exact price");
            Require(game.PlaceConstruction(second, now, fromStore: true) && game.Coins == 0 && !game.CanBuyAnother(id),
                $"{id} stops when the second placement spends the remaining beans");
            Require(FarmGame.TryLoad(map, game.Save(), now, out var saved) && saved.Coins == 0 &&
                saved.GetStructureId(first) == id && saved.GetStructureId(second) == id && !saved.CanBuyAnother(id),
                $"Both {id} placements and the final balance survive reload");
            repeated++;
        }
        Console.WriteLine($"Manor shop: {items.Length} products, {immediate} immediate, {items.Length - immediate - repeated} " +
            $"single placements, {repeated} repeatable products placed twice and reloaded.");
    }

    private IEnumerable<bool> VerifyStoreLocks()
    {
        VerifyRetailPlacementRules(CurrentTime);
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        Require(InManor, "Open the manor for the storefront check");
        SetFixtureBalance(Game, coins: 0, experience: 50, shells: 0);
        base.OnActiveChanged(true);
        Tap(new(946, 711));
        HashSet<string> LoadedSounds() => Resources.CaptureResidency("mole")
            .Where(r => r.Type == "wind.sound" && r.IsLoaded).Select(r => r.Id.Name).ToHashSet();
        var before = LoadedSounds();
        Tap(new(96, 376));
        var added = LoadedSounds();
        added.ExceptWith(before);
        const string click = "LevelUpCloseSound";
        Require(added.SetEquals(Audio != null && !before.Contains(click) ? [click] : []),
            $"First category may only acquire sound 37. Added {string.Join(", ", added)}.");
        if (Audio != null)
        {
            Require(FarmAudio?.IsPlaying(37) == true, "The first category sound starts immediately.");
            using var clip = Resources.Get<SoundClip>(new("mole", click)).Load();
            Console.WriteLine($"First category: {added.Count} new clip, {clip.Value.Buffer.Samples.Length * sizeof(short)} bytes of PCM.");
        }
        Tap(new(237, 356));
        Require(ManorStore.Merchandise(Game, 5) is [{ Id: 5001, CostGold: 30 }, { Id: 5002, Level: 5 }, ..] && Game.Level == 2,
            "Red house is bean-locked and the blue house is level-locked in the first row");
        yield return true;

        int Pixel(int[] frame, int cardLeft, int x, int y) => frame[(266 + y) * Width + cardLeft + x];
        int Rgb(int red, int green, int blue) => red | green << 8 | blue << 16;
        var locked = Capture("store-lock-level-and-beans");
        var assets = Resources.CaptureResidency("mole");
        Require(assets.Any(a => a.Id.Name == "StoreLockMask" && a.IsLoaded) &&
            !assets.Any(a => a.Id.Name == "TimedArcadeAtlas" && a.IsLoaded),
            "The store lock must not pin the entire arcade atlas.");
        Require(IsImageColor(Pixel(locked,558,25,27), Rgb(237,213,186), 4) &&
                IsImageColor(Pixel(locked,773,25,27), Rgb(237,231,224), 4),
            $"Neutral alpha-204 mask covers both cards over their distinct board tints: {Pixel(locked,558,25,27):X8}, {Pixel(locked,773,25,27):X8}");
        Tap(new(876, 369));
        yield return true;
        var switched = ReadFrame();
        Require(IsImageColor(Pixel(switched,558,25,27), Rgb(237,231,224), 4) &&
                IsImageColor(Pixel(switched,773,25,27), Rgb(237,213,186), 4),
            "Selecting the blue house switches the amber base tint and restores the red house's near-white tint");
        Tap(new(661, 369));
        Require(!InManor && !EditingObject, "two different cards never trigger a double purchase");
        testTime = testTime.AddMilliseconds(100);
        Tap(new(661, 369)); yield return true;
        MatchScreenArt(Capture("store-double-tap-no-beans"), "TravelCancel", 551, 438, 8);
        Require(Game.Coins == 0 && !EditingObject, "double tapping still observes the normal purchase gates");
        Tap(new(612, 464));
        SetFixtureBalance(Game, coins: 200);
        yield return true;
        var ready = Capture("store-lock-beans-restored");
        Require(IsImageColor(Pixel(ready,558,25,27), Rgb(255,133,0), 4) &&
                Pixel(ready,558,0,100) == Pixel(locked,558,0,100) && Pixel(ready,558,206,100) == Pixel(locked,558,206,100) &&
                Pixel(ready,773,25,27) == Pixel(locked,773,25,27),
            "Restored beans remove only the red house lock; the 202px mask does not cover the 207px board edges");

        Key(KeyCode.Escape);
        Tap(new(946, 711));
        SelectStoreItem(14286);
        yield return true;
        Capture("store-lock-membership");
        Require(ManorCatalog.Default.FindItem(14286) is { Level: 1, ClubTier: 2 } && Game.Level == 2 && Game.BonusCurrency == 0,
            "The weeping willow lacks membership and shells, so membership is the card's first lock");
        Key(KeyCode.Escape);
        SetFixtureBalance(Game, coins: 200, shells: 100);
        Tap(new(946, 711));
        SelectStoreItem(FarmGame.MermaidId);
        Tap(new(266, 683));
        yield return true;
        Require(!Game.WestBankOpen && !InManor && !EditingObject && Game.BonusCurrency == 100,
            "the mermaid requires the west crossing even with enough shells");
        Capture("store-mermaid-bridge");
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);

        Tap(new(946, 711));
        SelectStoreItem(FarmGame.LandId);
        Tap(new(266, 683));
        var first = new Tile(95, 18);
        PlaceOnMap(first, keepPlacing: true);
        Require(Game.Coins == 190 && PreviewTile is {} next && next != first &&
            Game.CanPreviewPlacement(null, next, FarmGame.LandId, false, false), "the second field is ready to confirm");
        TapEditTool(0);
        Require(!EditingObject && Game.Coins == 180 && Game.PlowWorkers.Count == 2 && Game.AtSeedBedLimit,
            "the second check buys one more field and the three-resident limit ends placement");
        Tap(new(946, 711));
        SelectStoreItem(FarmGame.LandId);
        Tap(new(266, 683));
        yield return true;
        Require(!InManor && !EditingObject && Game.Coins == 180, "the full estate cannot buy another field");
        MatchScreenArt(Capture("store-bed-limit"), "TravelCancel", 551, 438, 8);
        Console.WriteLine("Store locks passed: both cards use 202px neutral alpha 204 over amber or near-white board tint, focus swaps tint, the red house alone clears when funded, and willow 14286 is membership-gated.");
    }

    private Rect SelectStoreItem(int id)
    {
        int group = ManorStore.RetailGroup(id) ?? throw new InvalidOperationException($"No catalogue group for {id}");
        Tap(new(group < 11 ? 96 : 304, 376));
        int sub = group - (group < 11 ? 5 : 11);
        Tap(new(237 + sub % 3 * 275, sub < 3 ? 356 : 621));
        var items = ManorStore.Merchandise(Game, group);
        int index = Array.FindIndex(items, i => i.Id == id);
        Require(index >= 0, $"shop has product {id}");
        for (int page = 0; page < index / 4; page++) Key(KeyCode.Next);
        for (int j = 0; j < index % 4; j++) Key(KeyCode.Right);
        int offset = Math.Clamp(((index / 2) + 1) * 219 - 460, 0, Math.Max(0, ((items.Length + 1) / 2) * 219 - 460));
        Rect card = new(558 + index % 2 * 215, 266 + index / 2 * 219 - offset, 207, 207);
        Tap(new(card.X + 103, card.Y + 103));
        return card;
    }

    private IEnumerable<bool> VerifyStoreStock(bool cold)
    {
        const int bakery = 6002, repeatable = 7001, newProduct = 16094;
        const int tower = FarmGame.WaterTowerId, pick = FarmGame.MiningPickId;
        const int south = FarmGame.ExpandSouthId, snow = FarmGame.ClearSnowfieldId;
        if (!cold)
        {
            using var art = new ManorContent(Resources);
            var scene = ManorScene.Load(art.Data("Manor_home"));
            var earlier = CurrentTime.AddHours(-3);
            var farm = FarmGame.CreateEstate(scene.Map, earlier,
                [new(new(94, 9), 6004, 0, 0, 0), new(new(86, 15), FarmGame.GoodsWarehouseId, 0, 0, 0)]);
            SetFixtureBalance(farm, coins: 50000, experience: 604000, shells: 300);
            Require(farm.SelectConstruction(FarmGame.HighlandStepsId) &&
                farm.PlaceConstruction(FarmGame.HighlandStepSites[0], earlier), "build the snow-clearing prerequisite");
            farm.Update(0, CurrentTime);
            Storage.UserData.Write("manor/home.bin", farm.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.OwnedCount(6004) == 1 && Game.OwnedCount(FarmGame.GoodsWarehouseId) == 1 &&
            Game.OwnedCount(FarmGame.HighlandStepsId) == 1, "open the isolated stock fixture with its original prerequisites");

        Rect OpenProduct(int id)
        {
            Key((KeyCode)'B');
            if (id != tower) return SelectStoreItem(id);
            Tap(new(512, 376));
            return new(558, 266, 207, 207);
        }
        bool Masked(int[] frame, Rect card)
        {
            var corner = frame[(card.Y + 27) * Width + card.X + 25];
            return IsImageColor(corner, 237 | 213 << 8 | 186 << 16, 4);
        }
        void RejectDuplicate()
        {
            var before = (Game.Coins, Game.BonusCurrency, Game.Revision);
            Tap(new(266, 683));
            Require(!InManor && (Game.Coins, Game.BonusCurrency, Game.Revision) == before,
                "the locked buy button stays in the shop and keeps the same balances and contents");
            Tap(new(520, 464));
            Key(KeyCode.Escape);
            Require(InManor, "dismiss the ownership prompt and return to the manor");
        }

        foreach (int id in new[] { south, snow, pick })
        {
            Rect card = OpenProduct(id);
            yield return true;
            if (!cold)
            {
                Require(!Masked(ReadFrame(), card), $"{id} initially available");
                int coins = Game.Coins, shells = Game.BonusCurrency;
                var lockedMedals = ManorAchievements.All.Where(m => !Game.AchievementUnlocked(m.Id)).ToArray();
                var item = ManorCatalog.Default.FindItem(id)!;
                Tap(new(266, 683));
                if (item.CostVipGold > 0)
                {
                    yield return true;
                    MatchScreenArt(Capture($"store-stock-{id}-confirm"), "TravelCancel", 551, 438, 8);
                    Require(!InManor && Game.BonusCurrency == shells && Game.OwnedCount(id) == 0, $"{id} waits for shell confirmation");
                    Tap(new(612, 464));
                    yield return true;
                    Require(!Masked(ReadFrame(), card), $"{id} is still available after canceling the confirmation");
                    Require(!InManor && Game.BonusCurrency == shells && Game.OwnedCount(id) == 0, $"{id} can be canceled");
                    Tap(new(266, 683));
                    yield return true;
                    MatchScreenArt(ReadFrame(), "TravelConfirm", 386, 438, 8);
                    Tap(new(447, 464));
                }
                // Returning to the manor saves immediately, including any map expansion medal.
                var earned = lockedMedals.Where(m => Game.AchievementUnlocked(m.Id)).ToArray();
                Require(InManor && !EditingObject && Game.OwnedCount(id) == 1 &&
                    Game.Coins == coins - item.CostGold + earned.Sum(m => m.Gold) &&
                    Game.BonusCurrency == shells - item.CostVipGold + earned.Sum(m => m.Shells),
                    $"{id} charges once and returns to the map, coins {coins}->{Game.Coins}, shells {shells}->{Game.BonusCurrency}, {Game.Status}");
                card = OpenProduct(id);
                yield return true;
            }
            Require(Game.OwnedCount(id) == 1 && Masked(Capture($"store-stock-{id}{(cold ? "-reload" : "")}"), card),
                $"{id} has the ownership mask {(cold ? "after cold reload" : "upon reopening the shop")}");
            RejectDuplicate();
        }

        if (!cold)
        {
            OpenProduct(tower);
            Require(ManorStore.Merchandise(Game, 3)[3].Id == newProduct, "the original NEW item is fourth on the recommended shelf");
            var ribbonCard = new Rect(773, 485, 207, 207);
            Tap(new(ribbonCard.X + 103, ribbonCard.Y + 103));
            yield return true;
            using (var art = new ManorContent(Resources))
            using (var data = JsonDocument.Parse(art.Data("StoreFrameData")))
            {
                var newFrame = data.RootElement.GetProperty("frames").GetProperty("storeitemback_new");
                var ribbon = new Rect(newFrame[0].GetInt32(), newFrame[1].GetInt32(), newFrame[2].GetInt32(), newFrame[3].GetInt32());
                MatchScreenArt(Capture("store-stock-ribbon"), "StoreAtlas", ribbonCard.X + ribbonCard.Width - ribbon.Width, ribbonCard.Y, 6, ribbon);
            }
            Key(KeyCode.Escape);

            OpenProduct(bakery);
            Tap(new(266, 683));
            Require(EditingObject && Game.SelectedConstructionId == bakery, "unowned bakery opens a placement preview");
            Tile bakerySite = TowerPlacementPoint(bakery);
            PlaceOnMap(bakerySite);
            Require(InManor && Game.GetLand(bakerySite) == LandStage.Building && Game.OwnedCount(bakery) == 0,
                "the paid bakery is still under construction");
            Rect bakeryCard = OpenProduct(bakery);
            yield return true;
            Require(Masked(Capture("store-stock-bakery-building"), bakeryCard), "an unfinished building counts against the cap");
            RejectDuplicate();

            Rect towerCard = OpenProduct(tower);
            yield return true;
            Require(!Masked(ReadFrame(), towerCard), "unowned tower is available on the recommended shelf");
            Tap(new(266, 683));
            Tile towerSite = TowerPlacementPoint(tower);
            PlaceOnMap(towerSite);
            Require(InManor && Game.GetLand(towerSite) == LandStage.Ready, "placed the one-time tower through the shop");
            towerCard = OpenProduct(tower);
            yield return true;
            Require(Masked(Capture("store-stock-tower-placed"), towerCard), "the placed tower shows the mask");
            RejectDuplicate();
            Require(Game.StoreStructure(towerSite, CurrentTime), "move the original tower to the warehouse");

            Tile firstLog = TowerPlacementPoint(repeatable);
            Require(Game.SelectConstruction(repeatable) && Game.PlaceConstruction(firstLog, CurrentTime),
                "place the first unlimited decoration");
            Rect repeatableCard = OpenProduct(repeatable);
            yield return true;
            Require(!Masked(ReadFrame(), repeatableCard), "a repeatable item has no ownership mask after placement");
            Tap(new(266, 683));
            Require(EditingObject && Game.SelectedConstructionId == repeatable, "a second copy can still be ordered");
            Tile secondLog = TowerPlacementPoint(repeatable);
            PlaceOnMap(secondLog);
            Require(Game.StoreStructure(firstLog, CurrentTime) && Game.StoreStructure(secondLog, CurrentTime) &&
                Game.StoredCount(repeatable) == 2, "store two copies of the same decoration");
            int paid = Game.Coins, experience = Game.Experience;
            Key((KeyCode)'B');
            Tap(new(96,376)); Tap(new(237,356)); Tap(new(400,147));
            Tap(new(266,683));
            PlaceOnMap(firstLog, keepPlacing: true);
            Require(EditingObject && Game.StoredCount(repeatable) == 1 && Game.GetStructureId(firstLog) == repeatable &&
                Game.Coins == paid && Game.Experience == experience, "one more free copy remains in storage");
            yield return true;
            Capture("store-stock-repeat");
            TapEditTool(2);
            Require(!InManor && !EditingObject && Game.StoredCount(repeatable) == 1 && Game.Coins == paid,
                "canceling a repeated retrieval returns to the shop's refreshed inventory");
            Tap(new(266,683));
            PlaceOnMap(secondLog, keepPlacing: true);
            Require(!EditingObject && Game.StoredCount(repeatable) == 0 && Game.GetStructureId(secondLog) == repeatable &&
                Game.Coins == paid && Game.Experience == experience, "an empty stack ends placement without opening a paid draft");

            // Pin Lele's random draw so the same item is available from both entry points.
            typeof(FarmGame).GetField("giftPreviewId", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Game, repeatable);
            Require(Game.ClaimLeleDailyGift(repeatable, CurrentTime), "receive one matching log as a gift");
            OpenProduct(repeatable);
            Tap(new(266,683));
            var purchase = TowerPlacementPoint(repeatable);
            PlaceOnMap(purchase, keepPlacing: true);
            int price = ManorCatalog.Default.FindItem(repeatable)!.CostGold;
            Require(EditingObject && Game.GetStructureId(purchase) == repeatable && Game.Coins == paid - price &&
                Game.GiftInventory[repeatable] == 1, "the retail order pays for one log without taking the gift");
            TapEditTool(2);
            OpenProduct(repeatable);
            Tap(new(400,147));
            int giftIndex = Array.FindIndex(ManorStore.Merchandise(Game, ManorStore.Inventory), i => i.Id == repeatable);
            Require(giftIndex >= 0, "inventory lists the saved gift");
            for (int n = 0; n < Game.GetStoredStacks().Length + giftIndex; n++) Key(KeyCode.Right);
            yield return true;
            Capture("store-inventory-gift");
            Tap(new(266,683));
            var free = TowerPlacementPoint(repeatable);
            PlaceOnMap(free, keepPlacing: true);
            Require(!EditingObject && Game.GetStructureId(free) == repeatable && Game.Coins == paid - price &&
                !Game.GiftInventory.ContainsKey(repeatable), "the gift is free and never starts a paid preview");
        }

        Rect storedCard = OpenProduct(tower);
        yield return true;
        Require(Game.StoredCount(tower) == 1 && Game.OwnedCount(tower) == 0 &&
            Masked(Capture(cold ? "store-stock-tower-storage-reload" : "store-stock-tower-storage"), storedCard),
            "the stored singleton shows the mask with no copy on the map");
        RejectDuplicate();
        Console.WriteLine(cold ? "Store stock reload passed: both expansions, mining pick and stored tower remain locked."
            : "Store stock passed: immediate locks, construction, placed and stored tower, repeatable decor and exact NEW ribbon anchor.");
    }

    private IEnumerable<bool> VerifyNativeStore()
    {
        VerifyShelfPhysics();
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        if (InMainQuestDialog) { Tap(new(893, 703)); yield return true; }
        Require(InManor, "start store coverage from the manor");
        if (ResizeStoreWindow is {} resize)
        {
            SetFixtureBalance(Game, coins: 50000, experience: 300000);
            Key((KeyCode)'B');
            Tap(new(96, 376));
            Tap(new(237, 356));
            Loop.Post(() => resize(1100, 600));
            for (int i = 0; i < 90 && Viewport.Transform.OffsetX == 0; i++) yield return true;
            yield return true;
            int left = Viewport.EnclosingLogicalBounds.X;
            int width = PresentedFrameImage.Width;
            int columns = 2 + (width - Width) / 215;
            Require(columns >= 3, "wide shop lays out a third full column");
            int spare = width - Width - (columns - 2) * 215;
            int infoX = left + spare / 4;
            int thirdX = 661 + infoX + spare / 2 + 430;
            var products = ManorStore.Merchandise(Game, 5);
            Require(products.Length >= 3 && thirdX > Width, "the third card is outside the iPad reference canvas");
            void TouchAt(int id, int x, int y, InputTouchState state)
            {
                var pixel = new InputPoint(Viewport.Transform.LogicalToPixels(x, y));
                Input.Dispatch(InputEvent.Touch(new(id, pixel, pixel, state != InputTouchState.Pressed, state)));
            }
            TouchAt(1, thirdX, 369, InputTouchState.Pressed);
            TouchAt(2, 266 + infoX, 683, InputTouchState.Pressed);
            TouchAt(2, 266 + infoX, 683, InputTouchState.Released);
            Require(!InManor, "a second finger cannot purchase during a shelf gesture");
            TouchAt(1, thirdX, 369, InputTouchState.Released);
            testTime = testTime.AddSeconds(1);
            Tap(new(thirdX, 369));
            yield return true;
            Capture("store-wide-third-column", presented: true);
            Tap(new(left + width - 241, 142));
            yield return true;
            Require(InVipDetails, "the wide toolbar diamond opens VIP details");
            Capture("store-wide-vip", presented: true);
            Tap(new(left + width - 44, 44));
            Require(!InVipDetails && !InManor, "the safe-edge close button restores the wide shop");
            Tap(new(266 + infoX, 683));
            Require(InManor && Game.SelectedConstructionId == products[2].Id, "select and place the third wide-screen product");
            Key(KeyCode.Escape);
            Key((KeyCode)'B');
            Key(KeyCode.Return);
            Key(KeyCode.Return);
            Key(KeyCode.Right);
            Key(KeyCode.Return);
            Require(InManor && Game.SelectedConstructionId == products[1].Id, "engine keyboard focus buys the second product");
            Console.WriteLine($"D3D11 wide store passed at {width} logical pixels, {columns} columns; mouse selected product {products[2].Id}.");
            yield break;
        }
        Require(Game.BeginFishing() && Game.CompleteFishing(1, 950) && Game.Level >= 2, "unlock the red roof for this isolated test");
        using var art = new ManorContent(Resources);
        using var storeFrames = JsonDocument.Parse(art.Data("StoreFrameData"));
        void MatchStoreFrame(int[] frame, string name, int left, int top)
        {
            var icon = storeFrames.RootElement.GetProperty("frames").GetProperty(name);
            MatchScreenArt(frame, "StoreAtlas", left, top, 6,
                new(icon[0].GetInt32(), icon[1].GetInt32(), icon[2].GetInt32(), icon[3].GetInt32()));
        }
        Tap(new(946, 711)); yield return true;
        Require(!InManor, "the manor build sign opens the shop");
        int[] main = Capture("store-native-main");
        int coins = Game.Coins, shells = Game.BonusCurrency;
        Tap(new(512, 703)); yield return true;
        var title = storeFrames.RootElement.GetProperty("frames").GetProperty("storeTitle_3");
        MatchStoreFrame(Capture("store-featured-detail"), "storeTitle_3",
            512 - title[2].GetInt32() / 2, 90 - title[3].GetInt32() / 2 * 2);
        Require(!InManor && !EditingObject && Game.Coins == coins && Game.BonusCurrency == shells,
            "the featured link only highlights the product on the new arrivals shelf");
        Tap(new(963, 108));
        Tap(new(96, 376)); yield return true;
        int[] sub = Capture("store-native-construction");
        Require(!main.SequenceEqual(sub), "the six construction groups replace the five main categories");
        Tap(new(237, 356)); yield return true;
        MatchStoreFrame(Capture("store-native-details"), "gold", 228, 604);
        int uid = ManorStore.Merchandise(Game, 5)[0].Id;
        Tap(new(661, 369));
        testTime = testTime.AddMilliseconds(300);
        Tap(new(661, 369));
        Require(!InManor && !EditingObject, "a single tap or an interval of exactly 300 ms only selects a card");
        testTime = testTime.AddMilliseconds(299);
        Tap(new(661, 369));
        Require(InManor && EditingObject && Game.SelectedConstructionId == uid && Game.Coins == coins,
            "a second tap after 299 ms opens the original first building for placement without charging");
        Key(KeyCode.Escape);
        Key((KeyCode)'B');
        Tap(new(304, 376)); yield return true;
        Capture("store-native-decorations");
        Tap(new(512, 621)); yield return true;
        var shelf = Capture("store-native-decor-shelf");
        var selectedCard = UI.GetInputContext().FocusedNode;
        var grid = selectedCard?.Parent?.Parent as StoreShelf
            ?? throw new InvalidOperationException("No focused store shelf.");
        InputPoint At(int x, int y) => new(Viewport.Transform.LogicalToPixels(x, y));
        void Wheel(int x, int value) => Input.Dispatch(InputEvent.Mouse(new(At(x, 450), InputButtonState.Released, InputButtonState.Released, value)));
        // Sample the card borders, away from animated products and the tutorial arrow.
        int[] Borders(int[] frame) => Enumerable.Range(265, 440).Select(y => frame[y * Width + 565]).ToArray();
        Wheel(660, 0);
        Wheel(266, -120);
        yield return true;
        Require(Borders(ReadFrame()).SequenceEqual(Borders(shelf)), "Wheel over product details leaves the shelf still");
        Wheel(660, -240);
        yield return true;
        Require(!Borders(ReadFrame()).SequenceEqual(Borders(shelf)), "Wheel over the shelf scrolls the visible cards without a drag");
        Wheel(660, 0);
        yield return true;
        Require(Borders(ReadFrame()).SequenceEqual(Borders(shelf)), "Wheel up returns the shelf to its upper boundary");
        void Finger(int y, InputTouchState state) => Input.Dispatch(InputEvent.Touch(
            new(53, At(660, y), default, false, state)));
        void TickShelf() => base.OnUpdate(TimeSpan.FromSeconds(1d / 60));
        Finger(646, InputTouchState.Pressed);
        yield return true;
        Finger(506, InputTouchState.Moved);
        Finger(506, InputTouchState.Released);
        float released = grid.ScrollY;
        TickShelf();
        float firstStep = grid.ScrollY - released;
        for (int i = 0; i < 9; i++) TickShelf();
        float beforeLast = grid.ScrollY;
        TickShelf();
        float lastStep = grid.ScrollY - beforeLast;
        Require(Math.Abs(released - 140) < 1 && firstStep > lastStep && lastStep > 0,
            $"Touch release must coast and decelerate ({released}, {firstStep}, {lastStep}).");
        float stopped = grid.ScrollY;
        int priorBalance = Game.Coins;
        Tap(new(660, 470));
        for (int i = 0; i < 8; ++i) TickShelf();
        Require(UI.GetInputContext().FocusedNode == selectedCard, "Flicking and braking preserve the selected card for controller input.");
        Require(grid.ScrollY == stopped && Game.Coins == priorBalance && !InManor && !EditingObject,
            "Re-touching a moving shelf arrests it without making a purchase.");
        Console.WriteLine($"Shop touch: released at {released:F1}, step {firstStep:F2} -> {lastStep:F2}, stopped at {stopped:F1}.");
        Finger(570, InputTouchState.Pressed);
        yield return true;
        Finger(410, InputTouchState.Moved);
        Finger(410, InputTouchState.Invalid);
        float canceled = grid.ScrollY;
        for (int i = 0; i < 8; ++i) TickShelf();
        Require(grid.ScrollY == canceled && canceled > stopped, "Canceled touches never carry velocity into the shelf.");
        grid.SetScrollOffset(0, 0);

        void Mouse(int y, InputButtonState state) => Input.Dispatch(InputEvent.Mouse(new(At(660, y), state, InputButtonState.Released, 0)));
        Mouse(658, InputButtonState.Pressed); Mouse(309, InputButtonState.Pressed); Mouse(309, InputButtonState.Released);
        float mouseRelease = grid.ScrollY;
        TickShelf();
        Require(Math.Abs(mouseRelease - 349) < 1 && grid.ScrollY > mouseRelease,
            $"The shelf must keep sliding after a mouse flick, got {mouseRelease} -> {grid.ScrollY}.");
        Console.WriteLine($"Shop mouse: release {mouseRelease:F1}, next tick {grid.ScrollY:F1}.");
        yield return true;
        var dragged = Capture("store-native-scrolled");
        Tap(new(783, 142));
        yield return true;
        Require(InVipDetails, "the shop diamond opens the VIP information layer");
        var vip = Capture("store-vip");
        MatchScreenArt(vip, "StoreVipTitle", 389, 10, 8);
        void Slide(int x, InputButtonState state) => Input.Dispatch(InputEvent.Mouse(new(At(x, 444), state, InputButtonState.Released, 0)));
        Slide(870, InputButtonState.Pressed); Slide(755, InputButtonState.Pressed);
        Slide(256, InputButtonState.Pressed); Slide(256, InputButtonState.Released);
        yield return true;
        var moved = Capture("store-vip-scrolled");
        Require(Enumerable.Range(250 * Width, 360 * Width).Count(i => vip[i] != moved[i]) > 30000,
            "WindEngine drags the VIP cards horizontally");
        Key(KeyCode.Escape);
        yield return true;
        Require(!InVipDetails && Borders(ReadFrame()).SequenceEqual(Borders(dragged)),
            "closing the VIP layer restores the same shelf scroll offset");
        Tap(new(963, 108)); Tap(new(963, 108)); Tap(new(720, 376));
        yield return true;
        int[] exchange = Capture("store-native-exchange");
        Require(!dragged.SequenceEqual(exchange), "return through decorations to the five shell exchanges");
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(Game, 5);
        Tap(new(266, 683)); Tap(new(447, 464));
        Require(InManor && Game.Coins == coins + 500 && Game.BonusCurrency == 0, "the confirmed five-shell bundle pays 500 beans and returns to the manor");
        base.OnUpdate(TimeSpan.FromSeconds(2));
        yield return true;
        Tap(new(946, 711));
        SelectStoreItem(19001); yield return true;
        MatchStoreFrame(Capture("store-native-recruit"), "vipgold", 220, 603);
        int residents = Game.RecruitedResidentCount;
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(Game, 5);
        Tap(new(266, 683)); yield return true;
        Capture("store-native-recruit-confirm");
        Tap(new(612, 464));
        Require(Game.RecruitedResidentCount == residents && Game.BonusCurrency == 5, "cancel recruitment without debiting shells");
        Tap(new(266, 683)); Tap(new(447, 464));
        Require(InManor && !EditingObject && Game.RecruitedResidentCount == residents + 1 && Game.BonusCurrency == 0,
            "the five-shell recruitment returns directly to the manor");
        yield return true;
        int[] recruited = Capture("store-recruited");
        MatchMapAmount(art, recruited, new(512, 384), "HudMole", "+1");
        Tap(new(946, 711));
        Tap(new(280, 44)); yield return true;
        Tap(new(512, 686)); if (InCampaign) Key(KeyCode.Escape);
        Require(InManor && Game.Coins == coins + 500, "return from store to title and reopen the saved manor");
        Tap(new(946, 711)); Tap(new(720, 376)); Tap(new(266, 683)); yield return true;
        MatchScreenArt(ReadFrame(), "TravelCancel", 551, 438, 8);
        Tap(new(447, 464)); yield return true;
        Capture("store-shell-shortage");
        int[] shellCounts = [20, 105, 225, 370, 650, 1500, 3500];
        int earned = 0;
        for (int i = 0; i < shellCounts.Length; i++)
        {
            if (i > 0) Key(KeyCode.Right);
            var pack = SelectedShellOffer;
            Require(pack?.Id == i + 1 && pack.Count == shellCounts[i] && Game.BonusCurrency == earned,
                $"Selecting shell pack {i + 1} alone does not grant currency.");
            Tap(new(266, 683));
            earned += shellCounts[i];
            yield return true;
            Require(InShellPurchaseNotice && !EditingObject && Game.BonusCurrency == earned,
                "Each explicit claim credits the displayed pack exactly once.");
            if (i == 0) Capture("store-shell-receipt");
            Tap(new(520, 463));
            Require(!InShellPurchaseNotice && SelectedShellOffer == pack && Game.Coins == coins + 500 &&
                Game.BonusCurrency == earned && Game.RecruitedResidentCount == residents + 1,
                "Dismissing the receipt retains the selection and cannot grant twice.");
        }
        yield return true;
        Capture("store-shell-last-offer");
        Tap(new(266, 683)); Tap(new(520, 463));
        earned += 3500;
        Require(Game.BonusCurrency == earned, "The largest pack can be claimed again without a cooldown.");
        Key(KeyCode.Right);
        yield return true;
        Capture("store-shell-free-entry");
        Require(SelectedShellOffer?.Id == 8, "The free shortcut follows the seven packs.");
        Tap(new(266, 683));
        Require(InFreeShells && Game.BonusCurrency == earned, "The shortcut opens the same free page without auto-credit.");
        Key(KeyCode.Escape);
        Require(InManor, "closing the free page returns to the manor");
        Key((KeyCode)'B');
        Tap(new(783, 142)); yield return true;
        Require(InVipDetails, "the VIP layer can also open from the main shop");
        MatchScreenArt(Capture("store-vip-recharge"), "StoreVipRecharge", 729, 118, 8);
        Tap(new(855, 148)); yield return true;
        Capture("store-vip-shells");
        Require(InShellStore && Game.Coins == coins + 500 && Game.BonusCurrency == earned,
            "VIP information links to the first shell pack without charging");

        Console.WriteLine("D3D11 retail store: five main cards, both six-category trees, product selection, scroll, purchase and title return.");
    }
}
