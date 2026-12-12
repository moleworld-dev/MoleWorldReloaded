using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyMemberStoreAll(bool restart)
    {
        const int log = 7001, ore = 8001, warehouse = FarmGame.GoodsWarehouseId;
        Tile first = new(94, 9), second = new(84, 12), depot = new(86, 15), rock = new(106, 15);
        string extraSite = Path.Combine(runRoot, "member-store-all-site.txt");
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        if (!restart)
        {
            PrepareResidentCampaign();
            var farm = FarmGame.CreateEstate(scene.Map, CurrentTime, [
                new(first, log, 0, 4, 0), new(second, log, 0, 4, 0), new(depot, warehouse, 0, 4, 0)]);
            Require(farm.BeginFishing() && farm.CompleteFishing(1, 10000), "prepare the member's unlocked edit tool");
            farm.UpdateAchievements(0);
            Require(farm.FlipStructure(second, CurrentTime), "opposite facings distinguish both saved copies");
            Require(farm.SelectConstruction(log), "select the third copy in the fixture");
            Tile extra = (from x in Enumerable.Range(77, 15) from y in Enumerable.Range(11, 10)
                let site = new Tile(x, y) where farm.CanPreviewPlacement(null, site, log, false, false)
                orderby Math.Abs(x - 87) + Math.Abs(y - 17) select site).First();
            Require(farm.PlaceConstruction(extra, CurrentTime), "place the third small log");
            farm.Update(120, CurrentTime);
            Require(farm.GetStructureId(extra) == log && farm.OwnedCount(log) == 3, "three completed matching goods");
            File.WriteAllLines(extraSite, [extra.X.ToString(), extra.Y.ToString()]);
            Storage.UserData.Write("manor/home.bin", farm.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;

        int[] xy = File.ReadAllLines(extraSite).Select(int.Parse).ToArray();
        Tile third = new(xy[0], xy[1]);
        string receipt = Path.Combine(runRoot, "member-store-all-wallet.txt");
        bool UnrelatedStillPlaced(FarmGame farm) => farm.GetStructureId(rock) == ore && farm.StoredCount(ore) == 0 &&
            farm.GetStructureId(depot) == warehouse && farm.OwnedCount(warehouse) == 1;
        bool OnMap() => Game.GetStructureId(first) == log && !Game.IsFlipped(first) &&
            Game.GetStructureId(second) == log && Game.IsFlipped(second) && Game.GetStructureId(third) == log &&
            Game.OwnedCount(log) == 3 && Game.StoredCount(log) == 0;
        bool InStorage(FarmGame farm) => farm.GetStructureId(first) == 0 && farm.GetStructureId(second) == 0 &&
            farm.GetStructureId(third) == 0 && farm.OwnedCount(log) == 0 && farm.StoredCount(log) == 3 &&
            farm.StoredStructures.Count(s => s.Id == log && s.Flipped) == 1 && UnrelatedStillPlaced(farm);

        Require(InManor && Game.Level >= 5 && UnrelatedStillPlaced(Game), "ordinary warehouse and unrelated storable ore are on the member estate");
        if (restart)
        {
            int[] original = File.ReadAllLines(receipt).Select(int.Parse).ToArray();
            Require(InStorage(Game) && Game.Coins == original[0] && Game.Experience == original[1] && Game.BonusCurrency == original[2],
                "a fresh Windows process recovered three pieces in two facings, the untouched ore and the wallet");
            OpenPhysicalWarehouse(depot); yield return true;
            var rows = Game.WarehouseContents(warehouse);
            Require(rows is [{ Id: log, Grade: 0, Count: 3 }], "the physical warehouse lists three original logs as a single goods row");
            int[] frame = Capture("member-store-all-warehouse-reloaded");
            var title = art.Picture("EditStock");
            MatchScreenArt(frame, "EditStock", 841 - title.Width / 2, 41 - title.Height / 2, 8);
            Console.WriteLine($"Cold restart: the physical warehouse shows 3 x {ManorCatalog.Default.FindItem(log)!.Name}, one flipped. Ore and depot remain, wallet {Game.Coins}/{Game.Experience}/{Game.BonusCurrency}.");
            yield break;
        }

        Require(OnMap() && Game.CanStoreStructure(rock), "three matching pieces and a storable item of another kind");
        int beans = Game.Coins, xp = Game.Experience, shells = Game.BonusCurrency;
        File.WriteAllLines(receipt, [beans.ToString(), xp.ToString(), shells.ToString()]);
        Tap(new(946, 711)); Tap(new(701, 131)); yield return true;
        Tap(ToScreen(first)); yield return true;
        Require(EditingObject && PreviewTile == first && Game.CanStoreAllOfKind(first), "real shop edit sign and map select the placed log");
        Rect tool = EditToolRect(4);
        MatchScreenArt(Capture("member-store-all-tools"), "IslandStoreAll", tool.X, tool.Y, 5);
        TapEditTool(4); yield return true;
        int[] prompt = Capture("member-store-all-confirmation");
        MatchScreenArt(prompt, "TravelConfirm", 386, 438, 8);
        MatchScreenArt(prompt, "TravelCancel", 551, 438, 8);
        Require(OnMap() && UnrelatedStillPlaced(Game), "opening the bulk prompt makes no change to the estate");
        Tap(new(612, 464)); yield return true;
        Require(EditingObject && PreviewTile == first && OnMap() && Game.Coins == beans &&
            Game.Experience == xp && Game.BonusCurrency == shells, "cancel keeps all three goods, the wallet, and the original selection");
        MatchScreenArt(ReadFrame(), "IslandStoreAll", tool.X, tool.Y, 5);
        TapEditTool(4); Tap(new(447, 464));
        Require(StoringEditObjects, "confirmation starts the original timed storage sequence");
        var changes = new List<int>();
        for (int i = 0; i < 12 && StoringEditObjects; i++)
        {
            int before = Game.StoredCount(log);
            base.OnUpdate(TimeSpan.FromSeconds(1d / 24 + .000001));
            int after = Game.StoredCount(log);
            Require(after - before is 0 or 1 && after + Game.OwnedCount(log) == 3 && UnrelatedStillPlaced(Game),
                "each 24 Hz step transfers at most one matching piece");
            if (after != before) changes.Add(after);
        }
        Require(changes.Contains(2) && !StoringEditObjects, "an intermediate two-in-stock/one-on-map state was observed");
        yield return true;
        Require(!EditingObject && InStorage(Game) && Game.Coins == beans && Game.Experience == xp && Game.BonusCurrency == shells,
            "confirm clears the selection, stores exactly the three matching goods, and keeps the wallet and unrelated object");
        MatchScreenArt(Capture("member-store-all-map"), "EditBack", 877, 664, 6);
        var saved = Storage.UserData.Read("manor/home.bin");
        Require(saved != null && FarmGame.TryLoad(scene.Map, saved, CurrentTime, out var fromDisk) && InStorage(fromDisk),
            "the transaction is already saved before leaving the editor");
        Console.WriteLine($"Member store-all: 3 logs on map/0 in stock. Cancelled with all three intact. At 24 Hz stock changed to {string.Join(",", changes)}. Ended 0 on map/3 in stock. Different ore 1/0. Wallet unchanged at {beans} beans, {xp} XP and {shells} shells.");
    }
}
