using System.Buffers.Binary;
using MoleWorld.Simulation;

internal static class EventTests
{
    internal static void Run()
    {
        DateTimeOffset now = new(2026, 11, 30, 23, 55, 0, TimeSpan.FromHours(8));
        Tile[] sites = Enumerable.Range(0, 17).Select(i => new Tile(2 + i * 2, 4)).ToArray();
        var map = new FarmMap(39, 10, new(1, 4), sites);
        int[] structures = [1001, 2001, 1010, 6010, 6013];
        var game = FarmGame.CreateEstate(map, now, structures.Select((id, i) => new InitialEstateObject(sites[i], id, 0, 4, 0)));
        var fixture = game.Save();
        BinaryPrimitives.WriteInt32LittleEndian(fixture.AsSpan(17), 300_000);
        BinaryPrimitives.WriteInt32LittleEndian(fixture.AsSpan(29), 90_000_000);
        BinaryPrimitives.WriteInt32LittleEndian(fixture.AsSpan(33), 1000);
        Seal(fixture);
        Check(FarmGame.TryLoad(map, fixture, now, out game), "funded seasonal quest fixture");
        int slot = structures.Length;
        const ManorEvent whale = ManorEvent.Whale, club = ManorEvent.Club;

        void Click(Tile tile)
        {
            Check(game.Click(tile, now), "reachable quest object");
            game.Update(60, now);
        }
        void Wait(int seconds) { now = now.AddSeconds(seconds); game.Update(0, now); }
        void Reload() { Check(FarmGame.TryLoad(map, game.Save(), now, out var copy), "event save"); game = copy; }
        void Build(int id)
        {
            Check(game.SelectConstruction(id), $"select {id}"); Click(sites[slot++]);
            Wait(ManorCatalog.Default.FindItem(id)!.BuildSeconds);
            Check(game.OwnedCount(id) > 0, $"placed {id}");
        }
        void Harvest(int id, int count)
        {
            var crop = ManorCatalog.Default.FindItem(id)!;
            Tile plot = sites[crop.Type switch { 26 => 1, 30 => 2, _ => 0 }];
            Check(game.SelectPlant(id), $"buy seed {id}");
            for (int i = 0; i < count; i++)
            {
                Click(plot); Check(game.GetPlantId(plot) == id, $"plant {id} in {game.GetStructureId(plot)}: {game.Status}, coins {game.Coins}, shells {game.BonusCurrency}");
                Wait(crop.BuildSeconds); Click(plot);
            }
        }
        void Start(ManorEvent track, int id)
        {
            if (track == whale && !game.EventOpen(whale)) Check(game.EnrollWhaleEvent(now), "renew season");
            Check(game.CurrentEventQuest(track)?.Id == id && game.StartEventQuest(track, now), $"accept {track} {id}");
        }
        void Claim(ManorEvent track)
        {
            Reload();
            int before = game.Experience;
            var task = game.CurrentEventQuest(track)!;
            Check(game.ClaimEventQuest(track, now) && game.Experience == before + task.Experience &&
                !game.ClaimEventQuest(track, now), $"reward once {track} {task.Id}");
        }

        Check(!game.CanSelectConstruction(FarmGame.WhiteWhaleId) && !game.StartEventQuest(whale, now), "reward and monthly registration");
        byte[] beforeEnrollment = game.Save();
        List<int> changes = [];
        game.QuestWorkersChanged += changes.Add;
        Start(whale, 1);
        CheckSaveVersions(map, now, beforeEnrollment, game.Save());
        var whaleQuote = game.QuoteEventWorkRecall(whale, now)!.Value;
        Check(whaleQuote.Shells == 2 && !game.RecallEventWorkers(whaleQuote with { Series = club }, now) &&
            !game.RecallEventWorkers(whaleQuote with { QuestId = 4 }, now) &&
            !game.RecallEventWorkers(whaleQuote with { ReadyAtMilliseconds = now.ToUnixTimeMilliseconds() }, now) &&
            !game.RecallEventWorkers(whaleQuote with { Shells = 1 }, now), "only the quoted dispatch can be recalled");
        Check(FarmGame.TryLoad(map, game.Save(), now, out var early) && early.RecallEventWorkers(whaleQuote, now) &&
            early.AvailableResidentCount == 3 && early.BonusCurrency == game.BonusCurrency - 2 &&
            early.Experience == game.Experience && early.EventProgress(whale) == 1 &&
            !early.RecallEventWorkers(whaleQuote, now) && early.ClaimEventQuest(whale, now) &&
            !early.ClaimEventQuest(whale, now), "recall unlocks a single unclaimed reward");
        var shortFunds = game.Save();
        BinaryPrimitives.WriteInt32LittleEndian(shortFunds.AsSpan(33), 1);
        Seal(shortFunds);
        Check(FarmGame.TryLoad(map, shortFunds, now, out var poor) && !poor.RecallEventWorkers(whaleQuote, now) &&
            poor.BonusCurrency == 1 && poor.EventWorkRemaining(whale) == 600, "shortage preserves dispatch");
        Check(game.AvailableResidentCount == 1 && !game.StartEventQuest(whale, now), "dispatch two actual residents once");
        Wait(599); Reload();
        game.QuestWorkersChanged += changes.Add;
        Check(!game.RecallEventWorkers(whaleQuote, now) && game.QuoteEventWorkRecall(whale, now) == null &&
            !game.EventOpen(whale) && !game.ClaimEventQuest(whale, now) && game.EventWorkRemaining(whale) == 1, "month rollover preserves work");
        Wait(1); Reload();
        Check(changes.SequenceEqual([-2, 2]), "One departure and one return across a month boundary.");
        Check(game.AvailableResidentCount == 3 && game.EventProgress(whale) == 1 && !game.ClaimEventQuest(whale, now), "off-duty across months");
        Check(game.EnrollWhaleEvent(now) && !game.EnrollWhaleEvent(now.AddMonths(-1)), "clock rollback cannot renew twice");
        Claim(whale);
        Start(whale, 2); Harvest(3003, 20); Claim(whale);
        Start(whale, 3); Harvest(3011, 30); Claim(whale);
        Start(whale, 4); Wait(21600); Claim(whale);
        Start(whale, 5); Check(game.BeginDivine(now) && game.ClaimDivine(), "real divination"); Claim(whale);
        Start(whale, 6); Build(31179); Claim(whale);
        Start(whale, 7); Build(31180); Build(31180); Claim(whale);
        Start(whale, 8); Wait(1800); Claim(whale);
        Start(whale, 9); Harvest(3008, 30); Claim(whale);
        Start(whale, 10); Build(31178); Claim(whale); Reload();
        Check(game.GiftInventory[FarmGame.WhiteWhaleId] == 1, "delivered beluga");
        int coins = game.Coins; Build(FarmGame.WhiteWhaleId); Reload();
        now = now.AddMonths(1);
        Check(game.Coins == coins && !game.CanSelectConstruction(FarmGame.WhiteWhaleId) && !game.EnrollWhaleEvent(now),
            "whale placement is free and cannot be farmed");

        Start(club, 1);
        foreach (var part in FarmGame.BouquetRecipes.Single(b => b.Id == 3211).Materials) Harvest(part.Id, part.Count);
        Check(game.ComposeBouquet(3211), "Latin Kiss bouquet"); Build(3211); Claim(club);
        Start(club, 2);
        var expires = game.QuoteEventWorkRecall(club, now)!.Value;
        int wallet = game.BonusCurrency;
        Wait(36000);
        Check(!game.RecallEventWorkers(expires, now) && game.BonusCurrency == wallet, "natural expiry cancels a pending payment");
        Claim(club);
        Start(club, 3);
        Check(game.BeginCutFruit() && game.CompleteCutFruit(20, 0, 0, 1) && !game.ClaimEventQuest(club, now) &&
            game.BeginCutFruit() && game.CompleteCutFruit(20, 0, 0, 2), "matching fruit stage"); Claim(club);
        Start(club, 4); Harvest(3109, 50); Claim(club);
        Start(club, 5); Harvest(3013, 80); Claim(club);
        Start(club, 6);
        var fullShift = game.QuoteEventWorkRecall(club, now)!.Value;
        wallet = game.BonusCurrency;
        Check(fullShift.Shells == 4 && !game.RecallEventWorkers(expires, now) &&
            FarmGame.TryLoad(map, game.Save(), now, out var exact) && exact.RecallEventWorkers(fullShift, now) &&
            exact.BonusCurrency == wallet - 4, "exact twelve hours is two blocks per worker");
        now = now.AddMilliseconds(1);
        Reload();
        changes.Clear();
        game.QuestWorkersChanged += changes.Add;
        Check(game.QuoteEventWorkRecall(club, now) is { Shells: 2 } && game.RecallEventWorkers(fullShift, now) &&
            game.BonusCurrency == wallet - 2 && game.EventProgress(club) == 1 && game.EventWorkRemaining(club) == 0 &&
            !game.RecallEventWorkers(fullShift, now), "confirmation uses the lower quote even before a whole second passes");
        Check(changes.SequenceEqual([2]), "A repeated recall cannot duplicate the returning actors.");
        Claim(club);
        Start(club, 7); Build(22031); Build(22031); Claim(club);
        Start(club, 8);
        Check(game.EnterCandyHouse() && game.MixCandy([1101, 1102]) == 1201, "mix penguin candy");
        Check(!game.ClaimEventQuest(club, now) && game.DropCandy(1201, game.Map.Spawn, now) &&
            !game.ClaimEventQuest(club, now), "feeding requires the resident to eat");
        Wait((int)Math.Ceiling((game.CandyDrops[game.Map.Spawn].EatsAt - now.ToUnixTimeMilliseconds()) / 1000d)); Claim(club);
        Start(club, 9); Build(14288); Claim(club);
        Start(club, 10); Harvest(1103, 50); Claim(club); Reload();
        Check(game.CurrentEventQuest(whale) == null && game.CurrentEventQuest(club) == null &&
            game.ActiveQuestId == 1 && !game.ClaimEventQuest(club, now), "both ledgers finished independently of main quest");
    }

    private static void CheckSaveVersions(FarmMap map, DateTimeOffset now, byte[] empty, byte[] active)
    {
        // Registration toggles the event marker and leaves the preceding estate intact.
        int marker = 0;
        while (marker < empty.Length - 4 && empty[marker] == active[marker]) marker++;
        Check(marker < empty.Length - 4 && empty[marker] == 0 && active[marker] == 1, "event section begins");
        var damaged = active.ToArray();
        damaged[marker + 6] = 2; // First quest's acceptance byte.
        Seal(damaged);
        Check(!FarmGame.TryLoad(map, damaged, now, out _), "invalid acceptance flag rejected");
        damaged = active.ToArray();
        BinaryPrimitives.WriteInt64LittleEndian(damaged.AsSpan(marker + 11), now.AddHours(20).ToUnixTimeMilliseconds());
        Seal(damaged);
        Check(!FarmGame.TryLoad(map, damaged, now, out _), "impossible dispatch return time rejected");
        var truncated = active[..(marker + 14)];
        Seal(truncated);
        Check(!FarmGame.TryLoad(map, truncated, now, out _), "truncated event pair rejected");
    }

    private static void Seal(byte[] data)
    {
        uint sum = 2166136261;
        foreach (byte b in data.AsSpan(0, data.Length - 4)) sum = unchecked((sum ^ b) * 16777619);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(data.Length - 4), sum);
    }
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
