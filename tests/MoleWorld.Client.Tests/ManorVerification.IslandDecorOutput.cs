using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private const int IslandPetHousePeriod = 86_400, IslandPetHouseWarehouseDelay = 5;

    private IEnumerable<bool> VerifyIslandDecorOutput(string session, Action travel)
    {
        const int petHouseId = 14162, warehouseId = 32021;
        const int openingBeans = 10_000, openingShells = 100, openingPopularity = 500, price = 55;
        const int buildingXp = 540, buildingPopularity = 1620, outputXp = 270, outputPopularity = 864;
        int openingXp = IslandStoryLevelXp(18);
        var warehouse = new IslandTile(74, 21);
        using var content = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(content.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
        var catalog = JsonSerializer.Deserialize(content.Data("IslandStoreCatalog"), IslandStoreJson.Default.IslandStoreCatalog)!;
        var offer = catalog.Offers.Single(item => item.Id == petHouseId);
        var decor = map.Economy.Decor.Single(item => item.Id == petHouseId);
        Require(decor is { Level: 1, Width: 2, Height: 2, Coins: 0, Shells: price, BuildSeconds: 0,
            Xp: 500, Popularity: 1500, CooldownSeconds: IslandPetHousePeriod, OutputCoins: 0, OutputXp: 250,
            OutputPopularity: 800 } && offer is { Level: 1, Coins: 0, Shells: price, Group: 8 },
            "The Golden Island catalog matches the pet house's construction, price and daily output.");

        long Now() => CurrentTime.ToUnixTimeSeconds();
        IslandSave Read() => ReadAccountIsland();
        GoldenIslandGame Snapshot() => ReadIslandModel(map, Now);
        PlacedDecor? Placed(IslandSave state) => state.Decor.SingleOrDefault(item => item.Id == petHouseId);
        void CheckWallet(IslandSave state, bool bought, int claims)
        {
            Require(state.Coins == openingBeans && state.Potatoes == openingShells - (bought ? price : 0) &&
                state.Experience == openingXp + (bought ? buildingXp : 0) + outputXp * claims &&
                state.Popularity == openingPopularity + (bought ? buildingPopularity : 0) + outputPopularity * claims,
                $"Unexpected pet house balance after {claims} claims: {state.Coins} beans, {state.Potatoes} shells, {state.Experience} XP and {state.Popularity} popularity.");
        }
        long Remaining()
        {
            var model = Snapshot();
            var placed = Placed(model.State) ?? throw new InvalidDataException("The pet house has no saved placement.");
            return model.DecorProduction(placed, Now())?.RemainingSeconds ??
                throw new InvalidDataException("The placed pet house has no production cycle.");
        }

        bool first = session == "island-decor-output";
        bool warehouseReload = session == "island-decor-output-warehouse";
        Directory.CreateDirectory(images);
        if (first)
        {
            var seed = new GoldenIslandGame(map, null, openingXp, Now);
            seed.State.Coins = openingBeans;
            seed.State.Potatoes = openingShells;
            seed.State.Popularity = openingPopularity;
            seed.State.HasCollected = true;
            seed.State.Story = new() { LastQuestChapter = 2, ReadLevelChapter = true };
            seed.State.Decor.Add(new(warehouseId, warehouse));
            foreach (var medal in seed.Achievements.Where(medal => medal.Targets.Contains(petHouseId)))
                seed.State.MedalDates.TryAdd(medal.Id, Now());
            InstallIslandFixture(seed.State, openingXp);
        }
        else
        {
            CheckWallet(Read(), bought: true, claims: warehouseReload ? 2 : 1);
            Require(Remaining() == (warehouseReload ? IslandPetHouseWarehouseDelay : 1),
                "The cold estate has the expected remaining production time.");
        }

        travel();
        yield return true;
        var view = ActiveIslandView ?? throw new InvalidDataException("The Golden Island flight did not open the map.");
        Require(view.ShowingMap, "The funded fixture opens the ordinary island map.");

        Rect? Flag(IslandTile site) => view.DecorProductionFlagBounds(new(petHouseId, site));
        static Vector2 Center(Rect box) => new(box.X + box.Width / 2, box.Y + box.Height / 2);
        void ClaimFlag(IslandTile site, string screenshot)
        {
            var flag = Flag(site) ?? throw new InvalidDataException("The mature pet house has no reward flag.");
            MatchScreenArt(Capture(screenshot), "HudExperience", flag.X, flag.Y, 8);
            Tap(Center(flag));
        }
        void Tool(int index) => Tap(Center(view.IslandEditTool(index)));
        void Tick() => base.OnUpdate(TimeSpan.FromMilliseconds(20));

        IslandTile site;
        if (first)
        {
            CheckWallet(Read(), bought: false, claims: 0);
            Tap(new(945, 718));
            Tap(new(96, 376));
            Tap(new(237, 621));
            int offersOnShelf = catalog.Offers.Count(item => item.Group == offer.Group);
            for (int i = 0; i < offersOnShelf && view.SelectedStoreId != petHouseId; i++) Key(KeyCode.Right);
            Require(view.InIslandStore && view.SelectedStoreId == petHouseId, "Select the pet house on the ordinary retail shelf.");
            yield return true;
            MatchScreenArt(Capture("01-pet-house-shelf"), decor.Art,
                54 + (207 - decor.PixelsWide) / 2, 350 + (207 - decor.PixelsHigh) / 2, 8);
            Tap(new(266, 683));
            Require(view.ShowingMap && Placed(Read()) == null, "Choosing the pet house starts placement.");
            CheckWallet(Read(), bought: false, claims: 0);

            var probe = Snapshot();
            probe.ChooseDecor(decor);
            IslandTile? reachable = null;
            foreach (var tile in map.Walkable.Select(IslandTile.Read)
                .Where(tile => InMapView(view.IslandTileScreen(tile)))
                .OrderBy(tile => Vector2.DistanceSquared(view.IslandTileScreen(tile), new(475, 450))))
            {
                probe.ToPoint(tile.Center);
                while (probe.Walking) probe.Step(1);
                if (probe.PendingDecor == null) { reachable = tile; break; }
            }
            site = reachable ?? throw new InvalidDataException("No visible pet house footprint is reachable from the flight tile.");
            Tap(view.IslandTileScreen(site));
            for (int i = 0; i < 60 && Placed(Read()) == null; i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
            Require(Placed(Read())?.Site == site && Remaining() == 0, "The paid placement saves the pet house and its first ready batch.");
            CheckWallet(Read(), bought: true, claims: 0);
            yield return true;
            ClaimFlag(site, "02-first-pet-house-flag");
            Require(Flag(site) == null && Remaining() == IslandPetHousePeriod, "Clicking the flag consumes the batch and starts a full day.");
            CheckWallet(Read(), bought: true, claims: 1);
            yield return true;
            Capture("03-first-pet-house-claim");
            Console.WriteLine($"D3D11 pet house {petHouseId} at {site}: {openingShells} -> {openingShells - price} shells on placement; first flag paid {outputXp} XP and {outputPopularity} popularity.");
            Key(KeyCode.Escape);
            yield break;
        }

        site = Placed(Read())!.Site;
        Tap(view.IslandObjectScreen(petHouseId, site));
        Require(view.ShowingMap, $"Tapping the cooling pet house at {site} leaves the ordinary map open.");
        Require(Flag(site) == null, "A cold cooling pet house still has no reward flag.");
        CheckWallet(Read(), bought: true, claims: warehouseReload ? 2 : 1);
        yield return true;
        if (warehouseReload)
        {
            Require(Remaining() == IslandPetHouseWarehouseDelay, "Warehouse placement has a fresh deadline even after restarting.");
            Capture("07-warehouse-return-reload");
            shopTestTime = shopTestTime.AddSeconds(IslandPetHouseWarehouseDelay);
            Tick();
            yield return true;
            Require(Flag(site) != null, "The warehouse return is productive at its own deadline.");
            Tap(view.IslandObjectScreen(petHouseId, site));
            Require(Flag(site) == null && Remaining() == IslandPetHousePeriod, "The mature pet house body collects the same batch as the flag.");
            CheckWallet(Read(), bought: true, claims: 3);
            Console.WriteLine($"D3D11 pet house {petHouseId}: a second cold start retained the redeployed countdown; the mature body paid exactly one batch.");
            yield break;
        }

        Capture("04-pet-house-one-second-before");
        shopTestTime = shopTestTime.AddSeconds(1);
        Tick();
        yield return true;
        ClaimFlag(site, "05-pet-house-due-after-reload");
        CheckWallet(Read(), bought: true, claims: 2);
        Require(Flag(site) == null && Remaining() == IslandPetHousePeriod, "The second flag immediately starts the next cooldown.");
        Key(KeyCode.Escape);
        Require(InManor, "Leave the island after collecting the saved batch.");
        travel();
        yield return true;
        view = ActiveIslandView!;
        Tap(view.IslandObjectScreen(petHouseId, site));
        Require(Flag(site) == null && Remaining() == IslandPetHousePeriod, "Re-entering the island does not restore the collected batch.");
        CheckWallet(Read(), bought: true, claims: 2);

        shopTestTime = shopTestTime.AddSeconds(IslandPetHouseWarehouseDelay);
        Tap(new(945, 718));
        Tap(new(701, 131));
        Tap(view.IslandObjectScreen(petHouseId, site));
        Require(view.InIslandEdit && view.IslandEditSite == site, "Select the producing pet house in the ordinary island editor.");
        Tool(3);
        Tap(new(444, 466));
        var stored = Read();
        Require(Placed(stored) == null && stored.IslandGoods.GetValueOrDefault(petHouseId) == 1, "Store exactly one pet house.");
        CheckWallet(stored, bought: true, claims: 2);
        Tap(new(946, 718));
        Tap(new(964, 100));
        for (int i = 0; i < 8 && view.IslandObjectScreen(warehouseId, warehouse).X < 120; i++) Key(KeyCode.Left);
        Tap(view.IslandObjectScreen(warehouseId, warehouse));
        Require(view.InIslandWarehouse, "Open the warehouse from its island map sprite.");
        Tap(new(854, 579));
        Tap(new(839, 187));
        Require(view.InIslandEdit && view.IslandEditSite.HasValue, "Take the same pet house out of warehouse stock.");
        var preview = view.IslandEditSite!.Value;
        for (int i = 0; i < Math.Abs(site.X - preview.X); i++)
            Key(site.X < preview.X ? KeyCode.Left : KeyCode.Right);
        for (int i = 0; i < Math.Abs(site.Y - preview.Y); i++)
            Key(site.Y < preview.Y ? KeyCode.Up : KeyCode.Down);
        Require(view.IslandEditSite == site, "Return the pet house to its former footprint.");
        Tool(0);
        var returned = Read();
        Require(Placed(returned)?.Site == site && returned.IslandGoods.GetValueOrDefault(petHouseId) == 0 &&
            Flag(site) == null && Remaining() == IslandPetHousePeriod, "Warehouse placement consumes the stock and starts a full new cooldown.");
        CheckWallet(returned, bought: true, claims: 2);
        yield return true;
        Capture("06-pet-house-warehouse-return");
        Console.WriteLine($"D3D11 pet house {petHouseId}: cold save one second early, on-time reward, re-entry, storage and redeployment all preserved the expected balance.");
    }
}
