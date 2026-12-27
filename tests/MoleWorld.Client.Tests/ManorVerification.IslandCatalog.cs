using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandCatalog(bool reload, Action travel)
    {
        const int gymId = 12001, dogId = 14137, washroomId = 32035, fragmentId = 31006, cardId = 20201, exchangeId = 25001;
        long Now() => CurrentTime.ToUnixTimeSeconds();
        void Tick(double seconds) => base.OnUpdate(TimeSpan.FromSeconds(seconds));
        static Vector2 Center(Rect box) => new(box.X + box.Width / 2, box.Y + box.Height / 2);
        PlacedDecor? Find(int id) => ReadAccountIsland().Decor.SingleOrDefault(item => item.Id == id);
        using var content = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(content.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
        var catalog = JsonSerializer.Deserialize(content.Data("IslandStoreCatalog"), IslandStoreJson.Default.IslandStoreCatalog)!;
        Require(catalog.Offers.Length == 472 && catalog.Offers.Select(offer => offer.Id).Distinct().Count() == 472,
            "The packed in-game shelf has every distinct original offer.");
        if (!reload)
        {
            int xp = IslandStoryLevelXp(52);
            var seed = new GoldenIslandGame(map, null, xp, Now);
            seed.State.Coins = 50_000;
            seed.State.Potatoes = 250;
            seed.State.Staff = 1;
            seed.State.HasCollected = true;
            seed.State.Story = new() { LastQuestChapter = 2, ReadLevelChapter = true };
            InstallIslandFixture(seed.State, xp);
        }

        travel();
        yield return true;
        var view = ActiveIslandView ?? throw new InvalidDataException("The flight did not open Golden Island.");
        Require(view.ShowingMap, "Open the normal Golden Island map.");
        if (reload)
        {
            var cold = ReadAccountIsland();
            Require(Find(gymId) is { ConstructionReady: 0 } && Find(washroomId) is { ConstructionReady: 0 } &&
                Find(dogId)?.ProductionReady > Now() && cold.WashRoomReady > Now() && cold.Fragments.Contains(fragmentId) &&
                cold.XpCardUntil > Now() && cold.XpCardPercent == 120 && cold.HasBirds && Find(14182) == null,
                "Reload preserves the purchases, fragment and their independent deadlines.");
            Require(view.BeachWashRoomFlagBounds == null, "Reload does not restore a spent reward flag.");
            var restored = Capture("catalog-restored");
            MatchScreenArt(restored, "HudMultiplierGold", 10, 404, 5);
            MatchScreenArt(restored, "HudMultiplierXp", 10, 534, 5);
            shopTestTime = DateTimeOffset.FromUnixTimeSeconds(cold.XpCardUntil);
            Tick(.25);
            yield return true;
            var onlyGold = Capture("island-card-gold");
            var rates = ReadIslandModel(map, Now);
            Require(rates.CardYield(100, true, Now()) == 100 && rates.CardYield(100, false, Now()) == 150 &&
                Changed(restored, onlyGold, new(10,534,81,85)) > 1600, "The XP icon and multiplier expire at the same second");
            MatchScreenArt(onlyGold, "HudMultiplierGold", 10, 404, 5);
            shopTestTime = DateTimeOffset.FromUnixTimeSeconds(cold.GoldCardUntil);
            Tick(.25);
            yield return true;
            Require(Changed(onlyGold, Capture("island-card-ended"), new(10,404,81,85)) > 1600 &&
                rates.CardYield(100, false, Now()) == 100, "The income icon expires independently");
            yield break;
        }

        void Select(int id)
        {
            var offer = catalog.Offers.Single(item => item.Id == id);
            Tap(new(945, 718));
            if (offer.Group == 4) Tap(new(720, 376));
            else
            {
                bool decor = offer.Group >= 11;
                int sub = offer.Group - (decor ? 11 : 5);
                Tap(new(decor ? 304 : 96, 376));
                Tap(new(237 + sub % 3 * 275, sub < 3 ? 356 : 621));
            }
            for (int i = 0; i < catalog.Offers.Count(item => item.Group == offer.Group) && view.SelectedStoreId != id; i++)
                Key(KeyCode.Right);
            Require(view.InIslandStore && view.SelectedStoreId == id, $"Select original offer {id} from its retail shelf.");
        }

        PlacedDecor BuyAndPlace(int id, Vector2 preferred)
        {
            var offer = catalog.Offers.Single(item => item.Id == id);
            var type = map.Economy.Decor.Single(item => item.Id == id);
            var before = ReadAccountIsland();
            Tap(new(266, 683));
            Require(view.InIslandEdit && Find(id) == null && ReadAccountIsland().Potatoes == before.Potatoes &&
                ReadAccountIsland().Coins == before.Coins, $"Selecting {id} leaves its purchase pending until placement.");
            var probe = ReadIslandModel(map, Now);
            probe.ChooseDecor(type);
            var candidates = map.Walkable.Select(IslandTile.Read)
                .Where(tile => InMapView(view.IslandTileScreen(tile)))
                .OrderBy(tile => Vector2.DistanceSquared(view.IslandTileScreen(tile), preferred));
            foreach (var site in candidates)
            {
                probe.ToPoint(site.Center);
                while (probe.Walking) probe.Step(1);
                if (probe.PendingDecor != null) continue;
                ConfirmIslandDraft(view, site);
                Require(view.ShowingMap, "Limited and staffed purchases end placement after one item.");
                if (Find(id) is not {} placed) throw new InvalidDataException($"Purchase {id} did not commit at {site}.");
                var after = ReadAccountIsland();
                Require(placed.Site == site && after.Potatoes == before.Potatoes - offer.Shells &&
                    after.Coins == before.Coins - offer.Coins, $"Place {id} and pay the original price once.");
                return placed;
            }
            throw new InvalidDataException($"No valid visible location for {id}.");
        }

        var initial = ReadAccountIsland();
        var longShelf = catalog.Offers.Where(o => o.Group is >= 11 and <= 16)
            .GroupBy(o => o.Group).OrderByDescending(group => group.Count()).First();
        int firstOffer = longShelf.First().Id;
        Select(firstOffer);
        yield return true;
        var list = view.ActiveList ?? throw new InvalidOperationException("No island store list.");
        void Swipe(int y, InputTouchState phase) => Input.Dispatch(InputEvent.Touch(new(86,
            new InputPoint(Viewport.Transform.LogicalToPixels(655, y)), default, false, phase)));
        Swipe(630, InputTouchState.Pressed);
        yield return true;
        Swipe(480, InputTouchState.Moved);
        Swipe(480, InputTouchState.Released);
        float released = list.Offset;
        Tick(1d / 60);
        float firstStep = list.Offset - released;
        for (int i = 0; i < 9; ++i) Tick(1d / 60);
        float priorOffset = list.Offset;
        Tick(1d / 60);
        float lateStep = list.Offset - priorOffset;
        Require(Math.Abs(released - 150) < 1 && firstStep > lateStep && lateStep > 0,
            $"Island shop inertia: {released}, {firstStep} -> {lateStep}.");
        yield return true;
        Capture("island-shop-inertia");
        float interrupted = list.Offset;
        Swipe(400, InputTouchState.Pressed);
        Swipe(400, InputTouchState.Released);
        for (int i = 0; i < 4; ++i) Tick(1d / 60);
        Require(list.Offset == interrupted && view.SelectedStoreId == firstOffer &&
            ReadAccountIsland().Coins == initial.Coins && ReadAccountIsland().Potatoes == initial.Potatoes,
            "A braking touch on the island shelf never selects or buys the passing card.");
        Console.WriteLine($"Island shop touch: released at {released:F1}, step {firstStep:F2} -> {lateStep:F2}, stopped at {interrupted:F1}.");
        Key(KeyCode.Escape); Key(KeyCode.Escape); Key(KeyCode.Escape);
        Require(view.ShowingMap, "Return to the island after a store flick.");
        Tap(new(945, 718));
        int recommended = view.RecommendedOfferId;
        Require(catalog.Offers.Any(o => o.Id == recommended && o.Featured), "Recommend a product from the island's featured shelf.");
        Tap(new(512, 702));
        Require(view.InIslandStore && view.SelectedStoreId == recommended && ReadAccountIsland().Coins == initial.Coins &&
            ReadAccountIsland().Potatoes == initial.Potatoes, "The recommendation selects its product at no charge.");
        Tap(new(783, 142));
        yield return true;
        Require(InVipDetails, "The island store diamond opens VIP details.");
        Key(KeyCode.Escape);
        Require(!InVipDetails && !InManor && view.SelectedStoreId == recommended, "Closing VIP restores the island product.");
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Require(view.ShowingMap, "The restored recommendation shelf closes to the island.");
        Select(30105);
        Tap(new(266, 683));
        yield return true;
        Require(view.InIslandStore && ReadAccountIsland().Coins == initial.Coins,
            "The grill requires a level-five restaurant even when the buyer has enough beans, staff and levels.");
        Capture("catalog-restaurant-required");
        Key(KeyCode.Escape);
        Tap(new(783, 142));
        Tap(new(855, 148));
        yield return true;
        Capture("catalog-vip-shells");
        Require(view.SelectedIslandShell is { Id: 1, Count: 20 }, "VIP opens the island shell store after the five bean packs.");
        for (int i = 0; i < 6; i++) Key(KeyCode.Right);
        Require(view.SelectedIslandShell is { Id: 7, Count: 3500 }, "All seven island shell packs are selectable.");
        Tap(new(266, 683)); yield return true;
        Capture("catalog-shell-receipt");
        Tap(new(520, 464));
        int awarded = initial.Potatoes + 3500;
        Require(view.InIslandStore && ReadAccountIsland().Coins == initial.Coins &&
            ReadAccountIsland().Potatoes == awarded && Game.BonusCurrency == awarded, "The manor wallet receives the island grant once.");
        Key(KeyCode.Right);
        Require(view.SelectedIslandShell?.Id == 8, "The island shelf includes the original free entry.");
        Tap(new(266, 683));
        Require(InFreeShells && Game.BonusCurrency == awarded, "Free entry opens without changing the wallet.");
        Key(KeyCode.Escape);
        Require(view.ShowingMap && !InManor, "Return to the island map.");
        Tap(new(945, 718)); Tap(new(928, 376));
        Require(InFreeShells, "Island menu category 17 opens the free page.");
        Key(KeyCode.Escape);
        Tap(Center(view.FreeShellSign));
        yield return true;
        Capture("island-free-shells");
        Tap(new(388, 594)); Tap(new(388, 594));
        Key(KeyCode.Escape);
        Require(view.ShowingMap && !InManor && Game.BonusCurrency == awarded + 2000 &&
            ReadAccountIsland().Potatoes == awarded + 2000, "Repeated island claims use one shared wallet.");

        Select(30105);
        Key(KeyCode.Left);
        Require(view.InIslandStore && view.SelectedStoreId == 30104, "The island merchandise shelf remains usable.");
        for (int i = 0; i < 3; i++) Key(KeyCode.Left);
        Tap(new(661, 369));
        shopTestTime = shopTestTime.AddMilliseconds(300);
        Tap(new(661, 369));
        Require(view.InIslandStore && view.SelectedStoreId == 30101, "Exactly 300 ms is too late for a double purchase tap.");
        shopTestTime = shopTestTime.AddMilliseconds(299);
        Tap(new(661, 369));
        Require(view.InIslandEdit && view.IslandEditSite.HasValue && ReadAccountIsland().Coins == initial.Coins,
            "A second tap within 300 ms starts an unpaid shop preview.");
        yield return true;
        Capture("catalog-shop-preview");
        Key(KeyCode.Escape);
        Require(view.ShowingMap && ReadAccountIsland().Shops.Count == initial.Shops.Count &&
            ReadAccountIsland().Coins == initial.Coins, "Canceling a shop leaves buildings and funds intact.");

        Select(gymId);
        yield return true;
        Capture("catalog-gym-shelf");
        var gym = BuyAndPlace(gymId, new(470, 450));
        Require(gym.ConstructionReady == 0, "The purchased gym is active immediately.");
        yield return true;
        Capture("catalog-gym-placed");

        // The atlas crops are the intact upper body of original frames 14 and 20.
        // The neutral pose and full arm reach must stay on the same exercise anchor.
        var idle = new Rect(852, 74, 40, 39);
        var reach = new Rect(972, 146, 46, 39);
        var beforeExercise = ReadAccountIsland();
        Tap(view.IslandObjectScreen(gymId, gym.Site));
        for (int i = 0; i < 600 && view.IslandGymExercise == null; i++) Tick(.05);
        yield return true;

        (Vector2 Anchor, double Elapsed, bool Flip) Exercise() => view.IslandGymExercise ??
            throw new InvalidDataException("An available islander did not reach the gym for exercise.");
        void AdvanceExercise(double target)
        {
            for (int i = 0; i < 120 && Exercise().Elapsed < target; i++) Tick(.02);
        }
        void CheckStance(string shot, Rect region, int left, int top, int drop, bool mirrored)
        {
            var current = Exercise();
            var stance = GoldenIslandView.GymStance.At(current.Elapsed, current.Flip);
            Require(stance.Drop == drop && stance.Flip == mirrored, $"{shot}: expected {drop}px dip and mirror={mirrored} at {current.Elapsed:F2}s.");
            var anchor = current.Anchor;
            Require(InMapView(anchor), "The resident exercises on the visible map.");
            MatchScreenArt(Capture(shot), "Actor_island_mole", (int)MathF.Round(anchor.X) + (mirrored ? -left - region.Width : left),
                (int)MathF.Round(anchor.Y) + top, 12, region, mirrored);
        }

        var atStart = Exercise();
        Require(atStart.Elapsed < .30, "Each exercise starts from an upright stance.");
        CheckStance("catalog-gym-ready", idle, -17, -63, 0, atStart.Flip);
        AdvanceExercise(.95);
        yield return true;
        Require(Exercise().Elapsed is >= .85 and <= 1.15 && Exercise().Anchor == atStart.Anchor,
            "The resident lowers in place and holds the bottom of the repetition.");
        CheckStance("catalog-gym-squat", reach, -18, -51, 11, atStart.Flip);
        AdvanceExercise(1.82);
        yield return true;
        CheckStance("catalog-gym-rise", idle, -17, -63, 0, atStart.Flip);
        AdvanceExercise(GoldenIslandView.GymRepetitionSeconds + .95);
        yield return true;
        CheckStance("catalog-gym-alternate", reach, -18, -51, 11, !atStart.Flip);
        var afterExercise = ReadAccountIsland();
        Require(afterExercise.Coins == beforeExercise.Coins && afterExercise.Experience == beforeExercise.Experience &&
            afterExercise.Potatoes == beforeExercise.Potatoes && afterExercise.Popularity == beforeExercise.Popularity &&
            ReadIslandModel(map, Now).AvailableStaff == 1, "Exercise changes neither staff availability nor earned rewards.");

        Select(washroomId);
        yield return true;
        Capture("catalog-wc-shelf");
        var wc = BuyAndPlace(washroomId, new(710, 470));
        Require(wc.ConstructionReady == Now() + 21_600 && ReadIslandModel(map, Now).AvailableStaff == 0,
            "WC reserves a worker and the active gym halves its original twelve-hour construction.");
        shopTestTime = DateTimeOffset.FromUnixTimeSeconds(wc.ConstructionReady);
        Tick(2);
        Require(Find(washroomId)?.ConstructionReady == 0 && ReadIslandModel(map, Now).AvailableStaff == 1,
            "Construction completes at its saved deadline and releases the worker.");

        Select(dogId);
        yield return true;
        Capture("catalog-dog-shelf");
        var beforePet = ReadAccountIsland();
        Tap(new(266, 683));
        yield return true;
        var dog = Find(dogId) ?? throw new InvalidDataException("Buying the dog did not add it directly.");
        Require(view.ShowingMap && !view.InIslandEdit && ReadAccountIsland().Coins == beforePet.Coins - 10_000 &&
            ReadAccountIsland().Experience == beforePet.Experience + 1_000, "The dog appears immediately for its unit price.");
        var dogTarget = new IslandEditTarget(dogId, dog.Site);
        var startingPetPosition = view.IslandPetPosition(dogTarget) ??
            throw new InvalidDataException("The original dog is missing its roaming actor.");
        float moved = 0;
        for (int i = 0; i < 48 && moved <= 18; i++)
        {
            Tick(.25);
            if (view.IslandPetPosition(dogTarget) is {} position)
                moved = Vector2.Distance(startingPetPosition, position);
        }
        Require(moved > 18, "The dog follows a local walking route away from its placement without a service response.");
        yield return true;
        var dogFlag = view.DecorProductionFlagBounds(dogTarget) ?? throw new InvalidDataException("The new dog has no first reward.");
        var beforeDog = ReadAccountIsland();
        Tap(Center(dogFlag));
        Require(Find(dogId)?.ProductionReady == Now() + 86_400 && ReadAccountIsland().Experience > beforeDog.Experience,
            "The first dog reward pays experience once and starts its 24-hour cooldown.");
        yield return true;
        Capture("catalog-dog-collected");

        Require(view.BeachWashRoomFlagBounds is { } && ActiveWashRoom == null, "A completed WC offers its first reward round.");
        Tap(Center(view.BeachWashRoomFlagBounds!.Value));
        yield return true;
        Capture("catalog-wc-guide");
        var bath = ActiveWashRoom ?? throw new InvalidDataException("WC flag did not open the playable washroom.");
        Require(bath.IslandEntry && !bath.Practice, "WC flag starts a ranked island round.");
        var beforeRound = ReadAccountIsland();
        Key(KeyCode.Return);
        Key(new Random(2).NextDouble() > .5 ? KeyCode.Right : KeyCode.Left);
        for (int i = 0; i < 1200 && !bath.IsResult; i++) Tick(1d / 60);
        Require(bath.IsResult && bath.People > 0, "Play the island round through an earned result.");
        yield return true;
        Capture("catalog-wc-result");
        Key(KeyCode.Return);
        Tick(.1);
        var paid = ReadAccountIsland();
        Require(ActiveWashRoom == null && view.ShowingMap && view.BeachWashRoomFlagBounds == null &&
            paid.WashRoomReady == Now() + 43_200 && paid.Coins == beforeRound.Coins + bath.RewardCoins &&
            paid.Experience == beforeRound.Experience + bath.RewardXp,
            "Confirming the island round credits its rewards and persists a twelve-hour cooldown.");

        IslandSave BuyPack(int id)
        {
            var previous = ReadAccountIsland();
            var offer = catalog.Offers.Single(item => item.Id == id);
            Select(id);
            Tap(new(266, 683));
            Require(view.InIslandStore && ReadAccountIsland().Potatoes == previous.Potatoes, $"Offer {id} awaits shell confirmation.");
            Tap(new(444, 466));
            var after = ReadAccountIsland();
            Require(view.ShowingMap && after.Potatoes == previous.Potatoes - offer.Shells, $"Offer {id} charges the original shell price once.");
            return after;
        }

        var fragment = BuyPack(fragmentId);
        Require(fragment.Fragments.Contains(fragmentId) && fragment.Expansion == paid.Expansion,
            "A purchased map fragment persists without expanding the island.");
        Select(fragmentId);
        Tap(new(266, 683));
        Require(view.InIslandStore && ReadAccountIsland().Potatoes == fragment.Potatoes, "An already owned map fragment costs nothing.");
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Require(view.ShowingMap, "Leave the duplicate fragment notice and store.");
        var card = BuyPack(cardId);
        Require(card.XpCardPercent == 120 && card.XpCardUntil == Now() + 10_800, "The original growth card sets its multiplier and deadline.");
        Require(BuyPack(exchangeId).Coins == card.Coins + 500, "The premium shelf exchange credits the original 500 beans.");
        yield return true;
        MatchScreenArt(Capture("catalog-pack-purchases"), "HudMultiplierXp", 10, 534, 5);
        var secondCard = BuyPack(20204);
        Require(secondCard.GoldCardUntil == Now() + 86400 && secondCard.XpCardUntil == card.XpCardUntil,
            "Income and growth cards run on independent clocks");
        yield return true;
        var clocks = Capture("island-card-clocks");
        MatchScreenArt(clocks, "HudMultiplierXp", 10, 534, 5);
        MatchScreenArt(clocks, "HudMultiplierGold", 10, 404, 5);
        var beforeBirds = ReadAccountIsland();
        Select(14182);
        Tap(new(266, 683));
        Key(KeyCode.Escape);
        Require(view.InIslandStore && !ReadAccountIsland().HasBirds && ReadAccountIsland().Potatoes == beforeBirds.Potatoes,
            "Canceling a flock purchase leaves shells and ownership unchanged.");
        Tap(new(266, 683));
        Tap(new(444, 466));
        var birds = ReadAccountIsland();
        Require(view.ShowingMap && birds.HasBirds && Find(14182) == null && birds.Potatoes == beforeBirds.Potatoes - 15 &&
            birds.Experience == beforeBirds.Experience && birds.Popularity == beforeBirds.Popularity,
            "Island birds only cost shells, with no placement, building XP or popularity.");
        yield return true;
        for (int i = 0; i < 13; i++) Tick(.25);
        yield return true;
        Capture("catalog-birds");
        var sea = new IslandTile(111, 19);
        Select(33003);
        Tap(new(266, 683));
        Require(view.InIslandEdit && view.IslandEditSite != sea, "Ordinary water decorations start at the current camera.");
        Key(KeyCode.Escape);
        Select(33002);
        Tap(new(266, 683));
        Require(view.IslandEditSite == sea && ReadAccountIsland().Potatoes == birds.Potatoes,
            "The holiday ship starts at the original sea tile without charging during its preview.");
        yield return true;
        Capture("catalog-ship-preview");
        Key(KeyCode.Escape);
        Require(view.ShowingMap && Find(33002) == null && ReadAccountIsland().Potatoes == birds.Potatoes,
            "Canceling the ship keeps its full price.");
        Select(33001);
        Tap(new(266, 683));
        Require(view.IslandEditSite == sea, "The whale uses the same original sea tile.");
        ConfirmIslandDraft(view, sea);
        Require(Find(33001)?.Site == sea && view.IslandEditSite == sea && ReadAccountIsland().Coins == birds.Coins - 10_000,
            "The next whale preview returns to the fixed position and charges only for the placed whale.");
        ConfirmIslandDraft(view, sea);
        Require(Find(33001)?.Site == sea && ReadAccountIsland().Coins == birds.Coins - 10_000,
            "An occupied water tile cannot charge for another whale.");
        Key(KeyCode.Escape);
        Require(view.ShowingMap, "Cancel the additional whale and return to the map.");
        yield return true;
        Capture("catalog-whale");
        Console.WriteLine("D3D11 Golden Island: 472 offers, gym, WC, water placement, dogs, birds, production, WC round, map fragment and cards passed.");
    }
}
