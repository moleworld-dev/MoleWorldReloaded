using MoleWorld.Client;
using MoleWorld.Simulation;
using System.Text.Json;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool StoreSession { get; init; }
    internal bool StoreLockSession { get; init; }
    internal string? StoreStockSession { get; init; }
    internal Action<int, int>? ResizeStoreWindow { get; init; }

    private IEnumerable<bool> VerifyStoreLocks()
    {
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor, "Open the manor for the storefront check");
        SetFixtureBalance(Game, coins: 0, experience: 50, shells: 0);
        Tap(new(946, 711));
        Tap(new(96, 376));
        Tap(new(237, 356));
        Require(ManorStore.Merchandise(Game, 5) is [{ Id: 5001, CostGold: 30 }, { Id: 5002, Level: 5 }, ..] && Game.Level == 2,
            "Red house is bean-locked and the blue house is level-locked in the first row");
        yield return true;

        int Pixel(int[] frame, int cardLeft, int x, int y) => frame[(266 + y) * Width + cardLeft + x];
        int Rgb(int red, int green, int blue) => red | green << 8 | blue << 16;
        var locked = Capture("store-lock-level-and-beans");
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
                var item = ManorCatalog.Default.FindItem(id)!;
                Tap(new(266, 683));
                Require(Game.Coins == coins - item.CostGold && Game.BonusCurrency == shells - item.CostVipGold,
                    $"{id} charges its catalogue cost once");
                yield return true;
            }
            Require(Game.OwnedCount(id) == 1 && Masked(Capture($"store-stock-{id}{(cold ? "-reload" : "")}"), card),
                $"{id} has the ownership mask {(cold ? "after cold reload" : "without closing the shop")}");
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

            Require(Game.SelectConstruction(repeatable) && Game.PlaceConstruction(TowerPlacementPoint(repeatable), CurrentTime),
                "place the first unlimited decoration");
            Rect repeatableCard = OpenProduct(repeatable);
            yield return true;
            Require(!Masked(ReadFrame(), repeatableCard), "a repeatable item has no ownership mask after placement");
            Tap(new(266, 683));
            Require(EditingObject && Game.SelectedConstructionId == repeatable, "a second copy can still be ordered");
            TapEditTool(2);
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
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        Require(InManor, "start store coverage from the manor");
        if (ResizeStoreWindow is {} resize)
        {
            SetFixtureBalance(Game, coins: 50000, experience: 300000);
            Key((KeyCode)'B');
            Tap(new(96, 376));
            Tap(new(237, 356));
            Loop.Post(() => resize(1100, 600));
            for (int i = 0; i < 90 && Render.ScreenScales.TransX == 0; i++) yield return true;
            yield return true;
            var wideScales = Render.ScreenScales;
            int left = (int)MathF.Floor(wideScales.InvMapTouchX(0));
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
                var pixel = new InputPoint(wideScales.TransX + x * wideScales.ScaleRatioX, wideScales.TransY + y * wideScales.ScaleRatioY);
                Input.Dispatch(InputEvent.Touch(new(id, pixel, pixel, state != InputTouchState.Pressed, state)));
            }
            TouchAt(1, thirdX, 369, InputTouchState.Pressed);
            TouchAt(2, 266 + infoX, 683, InputTouchState.Pressed);
            TouchAt(2, 266 + infoX, 683, InputTouchState.Released);
            Require(!InManor, "a second finger cannot purchase during a shelf gesture");
            TouchAt(1, thirdX, 369, InputTouchState.Released);
            Tap(new(thirdX, 369));
            yield return true;
            Capture("store-wide-third-column", presented: true);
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
        Tap(new(946, 711)); yield return true;
        Require(!InManor, "the manor build sign opens the shop");
        int[] main = Capture("store-native-main");
        Tap(new(96, 376)); yield return true;
        int[] sub = Capture("store-native-construction");
        Require(!main.SequenceEqual(sub), "the six construction groups replace the five main categories");
        Tap(new(237, 356)); yield return true;
        Capture("store-native-details");
        int uid = ManorStore.Merchandise(Game, 5)[0].Id;
        int coins = Game.Coins;
        Tap(new(266, 683));
        Require(InManor && Game.SelectedConstructionId == uid && Game.Coins == coins, "choose original first building for placement");
        Key(KeyCode.Escape);
        Key((KeyCode)'B');
        Tap(new(304, 376)); yield return true;
        Capture("store-native-decorations");
        Tap(new(512, 621)); yield return true;
        var shelf = Capture("store-native-decor-shelf");
        var scales = Render.ScreenScales;
        InputPoint At(int x, int y) => new(scales.TransX + x * scales.ScaleRatioX, scales.TransY + y * scales.ScaleRatioY);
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
        void Mouse(int y, InputButtonState state) => Input.Dispatch(InputEvent.Mouse(new(At(660, y), state, InputButtonState.Released, 0)));
        Mouse(658, InputButtonState.Pressed); Mouse(309, InputButtonState.Pressed); Mouse(309, InputButtonState.Released);
        yield return true;
        var dragged = Capture("store-native-scrolled");
        Tap(new(963, 108)); Tap(new(963, 108)); Tap(new(720, 376));
        yield return true;
        int[] exchange = Capture("store-native-exchange");
        Require(!dragged.SequenceEqual(exchange), "return through decorations to the five shell exchanges");
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(Game, 5);
        Tap(new(266, 683)); Tap(new(447, 464));
        Require(InManor && Game.Coins == coins + 500 && Game.BonusCurrency == 0, "the confirmed five-shell bundle pays 500 beans and returns to the manor");
        Tap(new(946, 711));
        SelectStoreItem(19001); yield return true;
        Capture("store-native-recruit");
        int residents = Game.RecruitedResidentCount;
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(Game, 5);
        Tap(new(266, 683)); yield return true;
        Capture("store-native-recruit-confirm");
        Tap(new(612, 464));
        Require(Game.RecruitedResidentCount == residents && Game.BonusCurrency == 5, "cancel recruitment without debiting shells");
        Tap(new(266, 683)); Tap(new(447, 464));
        Require(Game.RecruitedResidentCount == residents + 1 && Game.BonusCurrency == 0, "confirm original five-shell recruitment");
        Tap(new(280, 44)); yield return true;
        Tap(new(512, 686)); if (InCampaign) Key(KeyCode.Escape);
        Require(InManor && Game.Coins == coins + 500, "return from store to title and reopen the saved manor");
        Tap(new(946, 711)); Tap(new(783, 142)); Tap(new(266, 683)); yield return true;
        MatchScreenArt(ReadFrame(), "TravelCancel", 551, 438, 8);
        Tap(new(447, 464)); yield return true;
        using var art = new ManorContent(Resources);
        var giftTitle = art.Picture("LevelGiftTitle");
        MatchScreenArt(Capture("store-shell-shortage-gifts"), "LevelGiftTitle",
            516 - giftTitle.Width / 2, 131 - giftTitle.Height / 2, 8);
        Require(Game.Coins == coins + 500 && Game.BonusCurrency == 0, "viewing earned shell gifts does not redeem or charge anything");
        Console.WriteLine("D3D11 retail store: five main cards, both six-category trees, product selection, scroll, purchase and title return.");
    }
}
