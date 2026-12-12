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
            seed.State.Potatoes = 100;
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
                cold.XpCardUntil > Now() && cold.XpCardPercent == 120,
                "Reload preserves the purchases, fragment and their independent deadlines.");
            Require(view.BeachWashRoomFlagBounds == null, "Reload does not restore a spent reward flag.");
            Capture("catalog-restored");
            yield break;
        }

        void Select(int id)
        {
            var offer = catalog.Offers.Single(item => item.Id == id);
            Tap(new(945, 718));
            if (offer.Group == 4) Tap(new(720, 376));
            else
            {
                int sub = offer.Group - 5;
                Tap(new(96, 376));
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
            Require(view.ShowingMap && Find(id) == null && ReadAccountIsland().Potatoes == before.Potatoes &&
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
                Tap(view.IslandTileScreen(site));
                for (int i = 0; i < 140 && Find(id) == null; i++) Tick(.25);
                if (Find(id) is not {} placed) throw new InvalidDataException($"Purchase {id} did not commit at {site}.");
                var after = ReadAccountIsland();
                Require(placed.Site == site && after.Potatoes == before.Potatoes - offer.Shells &&
                    after.Coins == before.Coins - offer.Coins, $"Place {id} and pay the original price once.");
                return placed;
            }
            throw new InvalidDataException($"No valid visible location for {id}.");
        }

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
        var dog = BuyAndPlace(dogId, new(530, 570));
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
        Capture("catalog-pack-purchases");
        Console.WriteLine("D3D11 Golden Island: 472 original offers, paid gym/WC/dog placement, gym-halved construction, dog production, ranked WC round, map fragment, growth card and currency pack passed.");
    }
}
