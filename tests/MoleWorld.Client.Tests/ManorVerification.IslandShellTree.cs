using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandShellTree(bool restart, Action travel)
    {
        const int id = 32015, openingShells = 120, afterPurchase = 42, afterFirstHarvest = 47;

        using var art = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(art.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
        var offers = JsonSerializer.Deserialize(art.Data("IslandStoreCatalog"), IslandStoreJson.Default.IslandStoreCatalog)!;
        int plantOfferCount = offers.Offers.Count(offer => offer.Group == 13);
        IslandSave Read() => ReadAccountIsland();
        long Now() => shopTestTime.ToUnixTimeSeconds();
        var originalClock = shopTestTime;
        string firstClaim = Path.Combine(runRoot, "island-tree-first-claim.txt");
        if (!restart)
        {
            Require(Game.BeginFishing() && Game.CompleteFishing(1, IslandStoryLevelXp(18) - Game.Experience), "prepare a manor eligible to fly");
            var fresh = new GoldenIslandGame(map, null, Game.Experience, Now);
            fresh.State.Potatoes = openingShells;
            fresh.State.HasCollected = true;
            fresh.State.Story = new() { LastQuestChapter = 2 };
            InstallIslandFixture(fresh.State);
        }
        else shopTestTime = DateTimeOffset.FromUnixTimeSeconds(long.Parse(File.ReadAllText(firstClaim))).AddSeconds(10);
        travel(); yield return true;
        var view = ActiveIslandView!;
        void SelectTreeInStore()
        {
            Tap(new(945, 718)); Tap(new(304, 376)); Tap(new(787, 356));
            for (int i = 0; i < plantOfferCount && view.SelectedStoreId != id; i++) Key(KeyCode.Right);
            Require(view.InIslandStore && view.SelectedStoreId == id, "the original plant shelf offers shell tree 32015");
        }
        if (restart)
        {
            var cold = Read();
            var tree = cold.Decor.Single(d => d.Id == id);
            Require(cold.Potatoes == afterFirstHarvest && cold.ShellTree is { Growth: 0, Harvests: 1 } &&
                cold.ShellTree.FirstHarvestAt == shopTestTime.AddSeconds(-10).ToUnixTimeSeconds() &&
                view.ShellTreeFlagBounds == null, "cold restart preserves the first claim, cleared growth, lifespan and shell wallet");
            Tap(view.IslandObjectScreen(id, tree.Site)); yield return true;
            Require(view.InShellTreeWindow, "the placed tree remains available after restarting");
            Capture("island-shell-tree-after-restart");
            Tap(new(847, 699)); yield return true;
            Require(view.InShellTreeWindow && !view.InShellTreeNotice && Read().Potatoes == afterFirstHarvest && Read().ShellTree!.Harvests == 1,
                "the cleared tree has no gain button and cannot duplicate the five shells");
            Tap(new(979, 44));
            SelectTreeInStore(); Tap(new(266, 683)); yield return true;
            Capture("island-shell-tree-owned");
            Tap(new(520, 464)); yield return true;
            Require(view.InIslandStore && Read().Potatoes == afterFirstHarvest && Read().Decor.Count(o => o.Id == id) == 1,
                "the original one-tree notice leaves the owned tree and shell balance untouched");
            Console.WriteLine($"Fresh process: tree {tree.Site}, {cold.Potatoes} shells, {cold.ShellTree!.Harvests} claim, first harvest at {cold.ShellTree.FirstHarvestAt}.");
            yield break;
        }

        SelectTreeInStore();
        yield return true; Capture("island-shell-tree-offer");
        var prior = Read();
        var probe = ReadIslandModel(map, Now);
        var offer = probe.Decor(id);
        Require(offer is { Shells: 80, Limit: 1, Width: 3, Height: 3 }, "original eighty-shell, one-tree purchase");
        probe.ChooseDecor(offer);
        IslandTile? site = null;
        foreach (var tile in map.Walkable.Select(IslandTile.Read).OrderBy(t => Vector2.DistanceSquared(view.IslandTileScreen(t), new(540, 510))))
        {
            var screen = view.IslandTileScreen(tile);
            if (screen.X is < 270 or > 750 || screen.Y is < 360 or > 595) continue;
            probe.ToPoint(tile.Center);
            while (probe.Walking) probe.Step(1);
            if (probe.PendingDecor == null) { site = tile; break; }
        }
        Require(site.HasValue, "a reachable visible 3 x 3 parcel on the unexpanded island");
        Tap(new(266, 683));
        Require(!view.InIslandStore && Read().Potatoes == openingShells, "buy selects placement before charging shells");
        Tap(view.IslandTileScreen(site!.Value));
        for (int i = 0; i < 60 && !Read().Decor.Any(d => d.Id == id); i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
        var purchased = Read();
        Require(purchased.Decor.Count(d => d.Id == id && d.Site == site) == 1 && purchased.Potatoes == afterPurchase &&
            purchased.ShellTree is { Growth: 0, Harvests: 0, FirstHarvestAt: 0 } &&
            !prior.MedalDates.ContainsKey(20) && purchased.MedalDates.ContainsKey(20) &&
            purchased.Coins == prior.Coins + 2500 && purchased.Experience == prior.Experience + 3240 + 1500 &&
            purchased.Popularity == prior.Popularity + 5400 + 2000,
            "placing charges 80, gives tier-three building yields and separately awards the original two-shell purchase medal");
        Tap(view.IslandObjectScreen(id, site.Value)); yield return true;
        Require(view.InShellTreeWindow && view.ShellTreeFlagBounds == null, "tap the tree body to view its initial growth");
        var growthArt = art.Picture("ShellTreeGrowth");
        MatchScreenArt(Capture("island-shell-tree-growth"), "ShellTreeGrowth", 743 - growthArt.Width / 2, 530 - growthArt.Height / 2, 6);
        Tap(new(847, 699)); yield return true;
        Require(view.InShellTreeWindow && !view.InShellTreeNotice && Read().Potatoes == afterPurchase,
            "the unripe window hides the gain button and its position cannot pay a reward");
        Tap(new(979, 44));
        Key(KeyCode.Escape);
        Require(InManor, "leave the island with the purchased tree saved");

        // Apply incoming offline visits through the ordinary rule while the island window is closed.
        // Both gameplay UIs below read the same legitimately placed tree and its original purchase.
        const string estate = "manor/home.bin";
        var visits = ReadIslandModel(map, Now, visitorEstate: estate);
        int acceptedVisits = 0;
        for (int day = 0; day < 10 && visits.State.ShellTree!.Growth < 20; day++)
        {
            shopTestTime = originalClock.AddDays(day);
            foreach (string owner in new[] { "silt", "lele" })
            {
                int before = visits.State.ShellTree!.Growth;
                Require(visits.WaterGuestShellTree(owner, Now()) == 216 &&
                    visits.State.ShellTree.Growth == Math.Min(20, before + 4), "one same-day, tier-three offline return visit");
                acceptedVisits++;
                Require(visits.WaterGuestShellTree(owner, Now()) == 0 && visits.GetGuestShellTree(owner, Now()).CanWater == false &&
                    visits.State.ShellTree.Growth == Math.Min(20, before + 4) &&
                    visits.State.ShellTreeWateringExperience[estate] == 216 * acceptedVisits,
                    "repeat watering the same resident cannot duplicate growth or visitor XP");
                if (visits.State.ShellTree.Growth == 20) break;
            }
        }
        Require(acceptedVisits == 5 && visits.State.ShellTree!.CountdownStarted == Now(),
            "the fifth four-point return visit starts the 36-hour timer");
        Console.WriteLine($"Local visitor model: {acceptedVisits} accepted waterings across two residents, repeats rejected, {visits.State.ShellTreeWateringExperience[estate]} XP earned, 20 growth.");
        Game.SetGoldenIslandSave(visits.ExportSave());
        Game.SyncIslandWateringExperience(visits.State.ShellTreeWateringExperience[estate]);
        Storage.UserData.Write(IslandFixtureEstate, Game.Save());
        shopTestTime = shopTestTime.AddHours(36).AddSeconds(-1);
        travel(); yield return true;
        view = ActiveIslandView!;
        Require(view.ShellTreeFlagBounds == null && Read().Potatoes == afterPurchase, "growth 20 with one second left still pays nothing");
        Tap(view.IslandObjectScreen(id, site.Value)); yield return true;
        Require(view.InShellTreeWindow, "the fulfilled growth opens its countdown window");
        Capture("island-shell-tree-countdown");
        Tap(new(979,44));
        shopTestTime = shopTestTime.AddSeconds(1);
        base.OnUpdate(TimeSpan.FromMilliseconds(20)); yield return true;
        Require(view.ShellTreeFlagBounds.HasValue, "the mature reward flag appears at the exact 36-hour deadline");
        Capture("island-shell-tree-ripe");
        Tap(view.IslandObjectScreen(id, site.Value)); yield return true;
        Require(view.InShellTreeWindow && Read().Potatoes == afterPurchase, "viewing the mature tree does not claim it");
        var harvestArt = art.Picture("ShellTreeHarvest");
        MatchScreenArt(Capture("island-shell-tree-harvest-button"), "ShellTreeHarvest",
            847 - harvestArt.Width / 2, 699 - harvestArt.Height / 2, 8);
        Tap(new(979, 44)); yield return true;
        var flag = view.ShellTreeFlagBounds ?? throw new InvalidDataException("Closing details consumed the ready reward.");
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2)); yield return true;
        var claimed = Read();
        Require(claimed.Potatoes == afterFirstHarvest && claimed.ShellTree is { Harvests: 1, Growth: 0 } &&
            claimed.ShellTree.FirstHarvestAt == Now() && view.ShellTreeFlagBounds == null && !view.InShellTreeWindow,
            "the mature map flag pays five shells exactly once, resets growth and starts the lifespan");
        Capture("island-shell-tree-collected");
        File.WriteAllText(firstClaim, Now().ToString());
        Console.WriteLine($"Placed 32015 at {site.Value} for 80 shells, original medal #20 awarded 2 ({openingShells} -> {afterPurchase}), XP {prior.Experience} -> {purchased.Experience}, popularity {prior.Popularity} -> {purchased.Popularity}. No flag one second before 36 h. Mature flag paid 5 ({afterPurchase} -> {claimed.Potatoes}); first harvest at {Now()}.");
        Key(KeyCode.Escape);
    }
}
