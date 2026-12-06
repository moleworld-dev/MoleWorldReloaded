using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class TutorialQuestTests
{
    // The original home starts with a crop planted 30 seconds ago, a full red house and the juice room.
    private static readonly Tile Field = new(86,15), RedHouse = new(94,9), JuiceRoom = new(84,12);
    private static readonly FarmMap Map = new(185,36,new(85,17),[Field,RedHouse,JuiceRoom]);
    private static FarmGame Home(DateTimeOffset now) => FarmGame.CreateEstate(Map, now,
        [new(Field,1001,3001,4,30), new(RedHouse,5001,0,6,7200), new(JuiceRoom,6001,0,4,7200)], startTutorial:true);

    internal static void Run(DateTimeOffset now)
    {
        var game = Home(now);
        Tile first = new(71,19), second = new(78,19), house = new(60,20);
        Check(game.ActiveQuestId == 1 && game.AwaitingTutorialAcceptance && game.Coins == 300 &&
            game.Experience == 0 && game.BonusCurrency == 0 && game.ResidentCount == 3, "new home offers the first tutorial");
        Check(game.PlaceSeedBed(first,now), "can spend before accepting");
        game = Load(game,now);
        game.Update(0, now.AddSeconds(1));
        Check(game.GetLand(first) == LandStage.Ready && game.Experience == 10 && game.QuestProgress == 0 &&
            !game.CanClaimQuest && game.AcceptTutorialQuest() && game.QuestProgress == 0,
            "cold plow callback gives the field reward, completed ordinary land is not credited at acceptance");
        game = Home(now);
        Check(game.PlaceSeedBed(first,now) && game.AcceptTutorialQuest(now) && game.QuestProgress == 1,
            "land still being plowed when accepting counts as an unfinished order");
        game = Load(game,now);
        game.Update(0,now.AddSeconds(1));
        Check(game.GetLand(first) == LandStage.Ready && game.QuestProgress == 1 && !game.ClaimQuest(),
            "the original unfinished plot is not counted again when restored and completed");

        game = Home(now);
        void Accept(int id)
        {
            Check(game.ActiveQuestId == id && game.AwaitingTutorialAcceptance && !game.ClaimQuest() &&
                game.AcceptTutorialQuest(now) && !game.AwaitingTutorialAcceptance && !game.AcceptTutorialQuest(now),
                $"offer and accept quest {id} exactly once");
        }
        void Claim(int id, int xp)
        {
            int before = game.Experience;
            Check(game.ActiveQuestId == id && game.CanClaimQuest && game.ClaimQuest() &&
                game.Experience == before + xp && game.ActiveQuestId == id + 1 &&
                game.AwaitingQuestAcceptance && !game.ClaimQuest(),
                $"manual quest {id} reward and next offer");
        }
        void Build(int id, Tile site)
        {
            Check(game.SelectConstruction(id) && game.PlaceConstruction(site,now), $"place {id}: {game.Status}");
            game.Update(200,now);
            Check(game.GetStructureId(site) == id, $"built {id}: {game.Status}");
        }
        void Advance(int seconds)
        {
            now = now.AddSeconds(seconds);
            game.Update(0,now);
        }

        Accept(1);
        Build(1001,first);
        Build(1001,second);
        Advance(2);
        Claim(1,15);
        Check(game.SowField(first,3001,now) && game.QuestProgress == 0, "planting before accepting is not reported");
        Accept(2);
        Check(game.SowField(second,3001,now), "sow qualifying spinach");
        Claim(2,15);
        Accept(3);
        int shells = game.BonusCurrency;
        Check(game.FinishField(Field,now), "the native starter spinach is a legitimate harvest");
        Claim(3,30);
        Check(game.BonusCurrency == shells + 3 && game.Level == 2, "three quest shells after reaching level two");

        Build(5001,house);
        Check(game.QuestProgress == 0 && !game.CanClaimQuest, "early order cannot complete an unopened dialog");
        Accept(4);
        Claim(4,45);
        Accept(5);
        Check(!game.CanClaimQuest && game.GetLand(RedHouse) == LandStage.Ready, "starter house isn't a new completion");
        Advance(121);
        Claim(5,30);
        Accept(6);
        Build(14001,new(62,13));
        Build(14003,new(67,13));
        Claim(6,45);

        var busy = Load(game,now);
        Tile extra = new(47,17);
        Check(busy.SelectConstruction(1001) && busy.PlaceSeedBed(extra,now), "fourth resident supports a fourth bed");
        var plantTime = now.AddSeconds(2);
        busy.Update(0,plantTime);
        foreach (Tile site in new[] {Field,first,second,extra})
        {
            if (busy.GetPlantId(site) != 0) Check(busy.FinishField(site,plantTime),"clear previous crop");
            Check(busy.SowField(site,3001,plantTime),"assign resident to growing spinach");
        }
        Check(busy.AvailableResidentCount == 0 && !busy.AcceptTutorialQuest(plantTime) &&
            busy.AwaitingTutorialAcceptance && !busy.IsWorking, "failed dispatch keeps the offer and spends nothing");
        busy.Update(0,plantTime.AddSeconds(10));
        Check(busy.AcceptTutorialQuest(plantTime.AddSeconds(10)) && busy.IsWorking,
            "the same offer can be accepted when a resident returns");
        int residents = game.AvailableResidentCount;
        Accept(7);
        Check(game.IsWorking && game.AvailableResidentCount == residents - 1, "accepting 7 dispatches a resident without a second click");
        game = Load(game,now);
        Check(game.IsWorking && !game.AwaitingTutorialAcceptance && !game.DispatchResidents(now), "working receipt survives restart");
        Advance(9);
        Check(!game.CanClaimQuest, "before the 10-second deadline");
        Advance(1);
        Check(game.AvailableResidentCount == residents && !game.IsWorking, "resident returns before the reward is claimed");
        Claim(7,120);
        game = Load(game,now);
        Accept(8);
        Advance(19);
        Check(!game.CanClaimQuest, "before the 20-second deadline");
        Advance(1);
        Claim(8,180);
        int beforeShells = game.BonusCurrency;
        int dailyGift = game.PreviewLeleDailyGift(now)!.Value;
        game = Load(game,now);
        Check(game.PreviewLeleDailyGift(now) == dailyGift && !game.ClaimLeleDailyGift(dailyGift + 1,now) &&
            game.ClaimLeleDailyGift(dailyGift,now) && game.GiftInventory[dailyGift] == 1 &&
            game.PreviewLeleDailyGift(now) == null && !game.ClaimLeleGift(now) &&
            game.BonusCurrency == beforeShells && !game.ClaimTutorialLeleGift(now) && game.QuestProgress == 0,
            "ordinary daily gift received before quest acceptance");
        Accept(9);
        Check(game.ClaimTutorialLeleGift(now) && game.BonusCurrency == beforeShells + 1 && !game.ClaimTutorialLeleGift(now),
            "active quest gift is available once, independently of the daily gift");
        Claim(9,233);
        Check(!game.CanClaimLeleGift(now.AddDays(1).AddMilliseconds(-1)) && game.CanClaimLeleGift(now.AddDays(1)),
            "quest gift starts the full 86400-second cooldown shared by the home and the friends page");
        Accept(10);
        Build(6002,new(73,12));
        Claim(10,390);
        game.VisitNpcManor();
        Accept(11);
        Check(!game.VisitNpcManor() && !game.CanClaimQuest && !game.ReturnFromTutorialFriendRanking() &&
            game.OpenTutorialFriendRanking() && !game.CanClaimQuest, "a manor visit and merely opening the ranking cannot award 11");
        game = Load(game,now);
        Check(!game.ReturnFromTutorialFriendRanking() && game.OpenTutorialFriendRanking() &&
            game.ReturnFromTutorialFriendRanking() && !game.ReturnFromTutorialFriendRanking(),
            "the live return receipt is required and consumed exactly once");
        Claim(11,173);
        Check(!game.EnterEditMode(), "before accepting quest 12 editor entry is not credited");
        Accept(12);
        Check(game.EnterEditMode() && !game.EnterEditMode(), "enter the editor while quest 12 is active");
        Claim(12,150);
        game = Load(game, now);
        Check(game.ActiveQuestId == 13 && game.ActiveQuest?.TakeLevel == 5 && game.AwaitingQuestAcceptance &&
            !game.CanClaimQuest, "quest 13 survives a restart as an offer");
        game = LoadQuest(now, game.Save(), 13, xp: 0, phase: 2);
        Check(!game.CanAcceptQuest && !game.AcceptQuest(now) && game.QuestProgress == 0,
            "quest 13 waits for level five");
        game.ApplyIslandAccountChange(0, 0, 5_000);
        Check(game.CanAcceptQuest && game.QuestProgress == 0 && game.AcceptQuest(now) && !game.CanAcceptQuest &&
            !game.CanClaimQuest && !Load(game, now).AwaitingQuestAcceptance, "quest 13 must be accepted at level five");
        VerifyFullQuestTable(now);
        RunQuests14Through16(now);
        RunFinalQuest(now);
        Console.WriteLine("PASS original quests 1–386: offers, levels, acceptance credit, work and minigames, rewards and cold saves.");
    }

    internal static void RunFinalQuest(DateTimeOffset now)
    {
        const int finalQuest = 386, tent = 14202, level52Xp = 151_574_250, reward = 16_000;
        var game = LoadQuest(now, Home(now).Save(), finalQuest, level52Xp, phase: 2);
        game.ApplyIslandAccountChange(50_000, 0, 0);
        Check(game.ActiveQuest is { Title: "建造帐篷！", Action: "req_own", TakeLevel: 52, Quantity: 5, Experience: reward } quest &&
            quest.Objects.SequenceEqual([tent]) && game.CanAcceptQuest && game.AcceptQuest(now) &&
            game.QuestProgress == 0 && !game.ClaimQuest(), "quest 386 starts with five required pink tents");
        for (int built = 0; built < 5; built++)
        {
            var site = new Tile(61 + built * 8, 23);
            Check(game.SelectConstruction(tent) && game.PlaceConstruction(site, now) &&
                game.GetLand(site) == LandStage.Building && game.QuestProgress == built && !game.CanClaimQuest,
                $"placing tent {built + 1} leaves the quest waiting for completion");
            game.Update(0, now.AddMilliseconds(100));
            now = DateTimeOffset.FromUnixTimeMilliseconds(game.ResidenceWorkers[site].EndsAt);
            game.Update(0, now);
            Check(game.GetLand(site) == LandStage.Ready && game.OwnedCount(tent) == built + 1 &&
                game.QuestProgress == built + 1, $"finishing tent {built + 1} advances the objective once");
        }
        game = Load(game, now);
        int xp = game.Experience, coins = game.Coins, shells = game.BonusCurrency;
        Check(game.ActiveQuestId == finalQuest && game.CanClaimQuest && game.ClaimQuest() && game.Experience == xp + reward,
            "the cold-loaded final receipt pays the original 16000 XP");
        game = Load(game, now.AddSeconds(1));
        Check(game.ActiveQuest == null && game.IsQuestCompleted(finalQuest) && game.OwnedCount(tent) == 5 &&
            !game.AwaitingQuestAcceptance && !game.CanAcceptQuest && !game.AcceptQuest(now) &&
            !game.CanClaimQuest && !game.ClaimQuest() && game.Experience == xp + reward &&
            game.Coins == coins && game.BonusCurrency == shells, "the saved ending exposes no next quest and cannot pay twice");
        Console.WriteLine("PASS #386: five finished tents, 16000 XP exactly once, no next quest after cold load.");
    }

    internal static void RunQuests14Through16(DateTimeOffset now)
    {
        var start = now;
        Tile existing = new(76, 15), stored = new(66, 15), warehouse = new(59, 20);
        Tile restoredSite = new(66, 21), moved = new(95, 15);
        Tile[] purchases = [new(74, 21), new(81, 21), new(90, 21)];
        var map = new FarmMap(185, 36, new(85, 17), [Field, existing, stored, warehouse]);
        var estate = FarmGame.CreateEstate(map, now, [
            new(Field, 1001, 3007, 4, 90), new(existing, 7001, 0, 4, 0), new(stored, 7001, 0, 4, 0),
            new(warehouse, FarmGame.GoodsWarehouseId, 0, 4, 0)
        ], startTutorial: true);
        Check(estate.StoreStructure(stored, now), "put one existing log in the warehouse");
        var game = LoadQuest(now, estate.Save(), 14, xp: 950, phase: 2, map: map);
        Check(game.FinishField(Field, now) && game.InventoryCount(3007) == 1 && game.QuestProgress == 0 &&
            game.AcceptQuest(now) && game.QuestProgress == 0, "quest 14 does not count the previously harvested gourd");

        void Grow(int seedId, int seconds)
        {
            Check(game.SowField(Field, seedId, now), $"sow seed {seedId}: {game.Status}");
            now = now.AddSeconds(seconds);
            game.Update(0, now);
            Check(game.FinishField(Field, now), $"finish crop {seedId}: {game.Status}");
        }
        void HarvestFour(int seedId, int seconds)
        {
            for (int count = 1; count <= 4; count++)
            {
                Grow(seedId, seconds);
                Check(game.QuestProgress == count && game.CanClaimQuest == (count == 4),
                    $"one ripe harvest per action for {seedId}, {count}/4");
            }
        }
        void BuyLog(Tile site)
        {
            Check(game.SelectConstruction(7001) && game.PlaceConstruction(site, now), $"buy a small log: {game.Status}");
            game.Update(1000, now);
            Check(game.GetStructureId(site) == 7001, $"place the small log: {game.Status}");
        }

        Grow(3001, 20);
        Grow(3007, 1_300);
        Check(game.QuestProgress == 0 && game.InventoryCount(3007) == 1,
            "wrong crops and withered gourds do not count");
        HarvestFour(3007, 80);
        Check(game.ClaimQuest() && game.ActiveQuestId == 15 && game.AcceptQuest(now) && game.QuestProgress == 0 &&
            game.OwnedCount(7001) == 1 && game.StoredCount(7001) == 1, "preexisting and stored logs are not precredited");
        Check(game.MoveStructure(existing, moved, now) && game.FlipStructure(moved, now) &&
            game.PlaceStored(7001, 0, restoredSite, false, now) && game.QuestProgress == 0,
            "moving, flipping, and retrieving a log grant no progress");
        BuyLog(purchases[0]);
        Check(game.QuestProgress == 1 && game.StoreStructure(purchases[0], now) &&
            game.PlaceStored(7001, 0, purchases[0], false, now) && game.QuestProgress == 1,
            "placing a new log counts once across a storage cycle");
        Check(FarmGame.TryLoad(map, game.Save(), now, out game) && game.QuestProgress == 1,
            "partial log progress survives a cold save");
        BuyLog(purchases[1]);
        Check(game.QuestProgress == 2 && !game.CanClaimQuest, "two newly placed logs do not claim quest 15");
        BuyLog(purchases[2]);
        Check(game.QuestProgress == 3 && game.ClaimQuest() && game.ActiveQuestId == 16,
            "three newly placed logs claim quest 15");

        Grow(3006, 320);
        Check(game.QuestProgress == 0 && game.AcceptQuest(now) && game.QuestProgress == 0,
            "quest 16 starts after acceptance");
        Grow(3007, 80);
        Check(game.QuestProgress == 0, "gourds don't count toward tomatoes");
        HarvestFour(3006, 320);
        Check(game.ClaimQuest() && game.ActiveQuestId == 17 && game.AwaitingQuestAcceptance,
            "four tomatoes claim quest 16 and leave the next offer");

        now = start;
        game = LoadQuest(now, estate.Save(), 14, xp: 949, phase: 1, map: map);
        Check(game.FinishField(Field, now) && game.Level == 5 && game.QuestProgress == 0,
            "the harvest that raises the level does not count retroactively");
        game = LoadQuest(now, estate.Save(), 15, xp: 949, phase: 1, map: map);
        BuyLog(purchases[0]);
        Check(game.Level == 5 && game.QuestProgress == 0, "the log that raises the level does not count retroactively");
        BuyLog(purchases[1]);
        Check(game.QuestProgress == 1, "the next log placed at level five counts");
        VerifyInstantLogPlacement(start);
        Console.WriteLine("PASS original quests 14–16: ripe gourds and tomatoes, new log placements, warehouse, moving and leveling.");
    }

    private static void VerifyInstantLogPlacement(DateTimeOffset now)
    {
        Tile spawn = new(65, 20), across = new(100, 15), blocked = new(78, 14), outside = new(185, 15);
        Tile westernStrip = new(6, 15), leftBridge = new(35, 10), bridgeWater = new(36, 10);
        Tile[] neighbors = [FarmMap.Neighbor(spawn, -1, -1), FarmMap.Neighbor(spawn, -1, 1),
            FarmMap.Neighbor(spawn, 1, -1), FarmMap.Neighbor(spawn, 1, 1)];
        var map = new FarmMap(185, 36, spawn, [leftBridge], [new Tile(77, 14), .. neighbors],
            bridgeSites: [new BridgeSite(15002, leftBridge, [leftBridge, bridgeWater], [bridgeWater])],
            water: [bridgeWater], firstRoadColumn: 8, southExpansion: SouthExpansion.Original);
        FarmGame Estate(bool completedLeftBridge)
        {
            var estate = FarmGame.CreateEstate(map, now,
                completedLeftBridge ? [new(leftBridge, 15002, 0, 4, 0)] : [], startTutorial: true);
            var game = LoadQuest(now, estate.Save(), 15, xp: 950, phase: 2, map: map);
            Check(game.AcceptQuest(now) && game.SelectConstruction(7001), "select a new small log for quest 15");
            return game;
        }

        var game = Estate(completedLeftBridge: false);
        Check(neighbors.All(game.IsWalkBlocked) && !game.IsWalkBlocked(spawn) &&
            game.CanPreviewPlacement(null, across, 7001, false, false), "a valid footprint on the other side needs no route");
        int coins = game.Coins, xp = game.Experience;
        Check(game.PlaceConstruction(across, now) && game.GetLand(across) == LandStage.Ready &&
            game.GetStructureId(across) == 7001 && game.Coins == coins - 10 && game.Experience == xp + 10 &&
            game.QuestProgress == 1,
            "confirming pays and credits the log synchronously without an update or player walk");
        Check(FarmGame.TryLoad(map, game.Save(), now, out game) && game.GetStructureId(across) == 7001 &&
            game.Coins == coins - 10 && game.Experience == xp + 10 && game.QuestProgress == 1 &&
            game.SelectedConstructionId == 7001,
            "the immediate save contains exactly one finished log");
        Check(!game.PlaceConstruction(across, now) && !game.PlaceConstruction(outside, now) &&
            !game.PlaceConstruction(blocked, now) && game.Coins == coins - 10 &&
            game.Experience == xp + 10 && game.QuestProgress == 1,
            "repeat confirmation, out of bounds, and blocked footprints pay nothing");
        Check((game.ResidentBornAreaKey & 2) == 0 && game.CanPreviewPlacement(null, westernStrip, 7001, false, false) &&
            game.PlaceConstruction(westernStrip, now), "region five permits decor before completion of the left bridge");

        game = Estate(completedLeftBridge: true);
        coins = game.Coins;
        Check((game.ResidentBornAreaKey & 2) != 0 && !game.CanPreviewPlacement(null, westernStrip, 7001, false, false) &&
            !game.PlaceConstruction(westernStrip, now) && game.Coins == coins && game.QuestProgress == 0,
            "completing the left bridge disables region-five decor in preview and commit");
        Check(game.CanPreviewPlacement(null, across, 7001, false, false) && game.PlaceConstruction(across, now) &&
            game.Coins == coins - 10 && game.QuestProgress == 1,
            "the same estate still permits a legal unreachable footprint outside region five");
    }

    private static void VerifyFullQuestTable(DateTimeOffset now)
    {
        var quests = ManorCatalog.Default.Quests;
        Check(quests.Count == 386 && quests.All(q => q.IsAutomatic && q.Supported), "the whole original main quest table");
        byte[] pendingSave = Home(now).Save();
        foreach (var q in quests)
        {
            var pending = LoadQuest(now, pendingSave, q.Id, xp: int.MaxValue, phase: 2);
            Check(pending.CanAcceptQuest && !pending.CanClaimQuest && pending.QuestProgress == 0 &&
                !pending.IsWorking, $"offer original quest {q.Id}");
            bool staffed = q.Action != "req_work" || pending.AvailableResidentCount >= q.Objects[0];
            Check(pending.AcceptQuest(now) == staffed && pending.AwaitingQuestAcceptance != staffed, $"accept original quest {q.Id}");
            var ready = LoadQuest(now, pendingSave, q.Id, xp: int.MaxValue, phase: 1, progress: pending.QuestRequired);
            Check(ready.ClaimQuest() && ready.ActiveQuestId == q.Id + 1 && !ready.CanClaimQuest &&
                ready.AwaitingQuestAcceptance == (q.Id < quests.Count), $"claim original quest {q.Id}");
            if (q.Id == quests.Count)
            {
                var end = Load(ready, now);
                Check(end.ActiveQuest == null && !end.CanAcceptQuest && !end.AcceptQuest(now),
                    "no phantom offer after the original last quest");
            }
        }

        Tile bridge = new(110, 13), river = new(111, 13);
        var crossingMap = new FarmMap(185, 36, new(70, 20), [], [river],
            bridgeSites: [new BridgeSite(15001, bridge, [bridge, river], [river])], water: [river]);
        var crossing = LoadQuest(now, FarmGame.CreateEstate(crossingMap, now, [], startTutorial: true).Save(),
            13, xp: 5_000, phase: 2, map: crossingMap);
        Check(crossing.PlaceFirstBridge(now) && crossing.QuestProgress == 0 && !crossing.CanClaimQuest &&
            crossing.AcceptQuest(now) && crossing.CanClaimQuest && crossing.ClaimQuest() &&
            crossing.ActiveQuestId == 14 && crossing.AwaitingQuestAcceptance,
            "the unique bridge is recognized at acceptance and its reward opens the next offer");
        var beforeGame = LoadQuest(now, pendingSave, 33, xp: 20_000, phase: 2);
        Check(beforeGame.BeginMining() && beforeGame.CompleteMining(1, 0, 0, 1) && beforeGame.QuestProgress == 0 &&
            beforeGame.AcceptQuest(now) && beforeGame.BeginMining() && beforeGame.CompleteMining(1, 0, 0, 1) &&
            beforeGame.CanClaimQuest, "minigame progress begins at explicit acceptance");

        var work = quests.First(q => q.Id > 12 && q.Action == "req_work");
        var onAssignment = LoadQuest(now, pendingSave, work.Id, xp: int.MaxValue, phase: 2);
        Check(onAssignment.AcceptQuest(now) && onAssignment.IsWorking, "later mainline dispatch starts at acceptance");
        byte[] upgradedEstate = FarmGame.CreateEstate(Map, now,
            [new(JuiceRoom, 6003, 0, 5, 0)], startTutorial: true).Save();
        var pendingUpgrade = LoadQuest(now, upgradedEstate, 193, xp: 0, phase: 2);
        Check(!pendingUpgrade.CanAcceptQuest && pendingUpgrade.QuestProgress == 0,
            "an existing upgraded workshop does not advance a locked quest");
        pendingUpgrade.ApplyIslandAccountChange(0, 0, int.MaxValue);
        Check(pendingUpgrade.CanAcceptQuest && pendingUpgrade.QuestProgress == 0 &&
            pendingUpgrade.AcceptQuest(now) && pendingUpgrade.CanClaimQuest,
            "an existing upgraded workshop counts when its quest is accepted");
    }

    internal static FarmGame LoadQuest(DateTimeOffset now, byte[] template, int id, int xp, byte phase,
        int progress = 0, FarmMap? map = null, int? giftPreview = null)
    {
        byte[] bytes = (byte[])template.Clone();
        int cropBytes = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(25)) * 21;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(29 + cropBytes), xp);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(37 + cropBytes), id);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(41 + cropBytes), progress);
        bytes[^13] = phase; // Stage byte before the gift preview, empty island payload and checksum.
        if (giftPreview is int gift) BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(bytes.Length - 12), gift);
        uint checksum = 2166136261;
        foreach (byte value in bytes.AsSpan(0, bytes.Length - 4))
            checksum = unchecked((checksum ^ value) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(bytes.Length - 4), checksum);
        return FarmGame.TryLoad(map ?? Map, bytes, now, out var game)
            ? game : throw new InvalidOperationException($"main quest fixture {id}, v{FarmGame.SaveVersion}, stage {phase}");
    }

    private static FarmGame Load(FarmGame game, DateTimeOffset now) =>
        FarmGame.TryLoad(Map,game.Save(),now,out var loaded) ? loaded : throw new InvalidOperationException("tutorial save");

    private static void Check(bool value, string what)
    {
        if (!value) throw new InvalidOperationException(what);
    }
}
