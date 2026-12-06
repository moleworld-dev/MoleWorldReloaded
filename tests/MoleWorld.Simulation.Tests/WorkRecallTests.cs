using MoleWorld.Simulation;

internal static class WorkRecallTests
{
    private static readonly Tile BakeryField = new(7, 4);
    private static readonly FarmMap Map = new(12, 10, new(3, 4), [BakeryField]);
    private static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }

    internal static void Run(DateTimeOffset start)
    {
        var game = LivestockTests.FundedProfile(Map, start, quest: 22, shells: 5);
        Check(game.QuoteWorkRecall(start) is null && game.DispatchResidents(start), "the player must dispatch before a recall");
        var quote = game.QuoteWorkRecall(start.AddHours(9))!.Value;
        Check(quote.QuestId == 22 && quote.Shells == 2 && game.AvailableResidentCount == game.ResidentCount - 1,
            "a resident away for thirteen more hours costs two shells");
        var twelve = start.AddHours(10);
        Check(game.QuoteWorkRecall(twelve)!.Value is { Shells: 2, RemainingSeconds: 43200 } &&
            game.QuoteWorkRecall(twelve.AddMilliseconds(1))!.Value is { Shells: 1, RemainingSeconds: 43199 },
            "the price falls only after the exact twelve-hour boundary");
        Check(!game.RecallWorkers(quote with { QuestId = 23 }, twelve) &&
            !game.RecallWorkers(quote with { StartedAt = quote.StartedAt - 1 }, twelve) &&
            !game.RecallWorkers(quote with { Shells = 1 }, twelve) && game.BonusCurrency == 5,
            "a different assignment or an insufficient authorized price cannot charge the player");
        Check(FarmGame.TryLoad(Map, game.Save(), twelve, out var reloaded) && reloaded.IsWorking && reloaded.BonusCurrency == 5,
            "opening or dismissing a quote leaves the persisted dispatch untouched");
        int xp = reloaded.Experience;
        var confirm = twelve.AddMilliseconds(1);
        Check(reloaded.RecallWorkers(quote, confirm) && !reloaded.IsWorking && reloaded.CanClaimQuest &&
            reloaded.AvailableResidentCount == reloaded.ResidentCount && reloaded.Experience == xp && reloaded.BonusCurrency == 4,
            "confirmation recalculates a reduced price, releases the worker and leaves the reward to claim");
        Check(!reloaded.RecallWorkers(quote, confirm) && reloaded.BonusCurrency == 4, "double confirmation charges once");
        Check(FarmGame.TryLoad(Map, reloaded.Save(), confirm, out var claimable) && claimable.CanClaimQuest &&
            claimable.ClaimQuest() && claimable.ActiveQuestId == 23 && claimable.Experience == xp + 318 &&
            !claimable.RecallWorkers(quote, confirm), "the reward survives restart and cannot recall the next quest");

        var poor = LivestockTests.FundedProfile(Map, start, quest: 22, shells: 1);
        Check(poor.DispatchResidents(start) && !poor.RecallWorkers(poor.QuoteWorkRecall(start)!.Value,start) &&
            poor.BonusCurrency == 1 && poor.IsWorking, "insufficient shells keep the worker away");
        var stale = poor.QuoteWorkRecall(twelve.AddHours(1))!.Value;
        Check(poor.QuoteWorkRecall(start.AddHours(22).AddMilliseconds(-1))!.Value is { Shells: 1, RemainingSeconds: 0 } &&
            poor.QuoteWorkRecall(start.AddHours(22)) is null &&
            !poor.RecallWorkers(stale, start.AddHours(22)) && poor.CanClaimQuest && !poor.IsWorking && poor.BonusCurrency == 1,
            "arrival while the confirmation is open costs nothing");
        var two = LivestockTests.FundedProfile(Map, start, quest: 152, xp: 90_000_000);
        Check(two.DispatchResidents(start) && two.QuoteWorkRecall(start)!.Value.Shells == 6 &&
            two.QuoteWorkRecall(start.AddMilliseconds(1))!.Value.Shells == 4 &&
            two.QuoteWorkRecall(start.AddHours(12).AddMilliseconds(1))!.Value.Shells == 2, "each 24-hour worker is priced individually");
        Console.WriteLine("PASS main dispatch recall, exact millisecond boundaries, worker multiplier, insufficient funds, stale confirmations, natural arrival, saved reward and legacy dispatch.");
        BakeryDispatch(start);
        LateMainDispatch(start);
    }

    private static void BakeryDispatch(DateTimeOffset now)
    {
        var home = FarmGame.CreateEstate(Map, now, [new(BakeryField, FarmGame.LandId, 0, 4, 0)], startTutorial: true);
        var game = TutorialQuestTests.LoadQuest(now, home.Save(), 16, xp: 1614, phase: 1, progress: 4, map: Map);
        Check(game.ClaimQuest() && game.ActiveQuest is
            { Id: 17, Action: "req_work", TakeLevel: 6, Story: 8, Quantity: 120, Experience: 2250, BonusCurrency: 0 } job &&
            job.Objects.SequenceEqual([1]) && game.AwaitingQuestAcceptance && !game.CanAcceptQuest && !game.AcceptQuest(now),
            "claiming #16 opens the original bakery offer at level six");
        game.ApplyIslandAccountChange(0, 0, 1);
        Check(game.CanAcceptQuest && game.EnrollWhaleEvent(now) && game.StartEventQuest(ManorEvent.Whale, now) &&
            game.SowField(BakeryField, FarmGame.SpinachId, now), "a seasonal dispatch and a field reserve all three residents");

        List<(int Delta, int Working, int Available, bool Claimable)> changes = [];
        game.MainQuestWorkersChanged += delta => changes.Add((delta, game.MainQuestWorkingResidents, game.AvailableResidentCount, game.CanClaimQuest));
        var pending = game.Save();
        Check(game.AvailableResidentCount == 0 && !game.AcceptQuest(now) && !game.DispatchResidents(now) && changes.Count == 0 &&
            game.AwaitingQuestAcceptance && game.QuestProgress == 0 && game.Save().SequenceEqual(pending),
            "a shortage leaves #17 pending without spending shells, reserving a resident or starting a clock");
        Check(FarmGame.TryLoad(Map, pending, now, out var deferred) && deferred.CanAcceptQuest && !deferred.IsWorking &&
            deferred.QuestProgress == 0 && deferred.WorkRemaining(now) == 0,
            "the offer can be left unopened across a save without implicitly dispatching");

        var departure = now.AddSeconds(10);
        var deadline = departure.AddSeconds(120);
        var justBefore = deadline.AddMilliseconds(-1);
        int xp = game.Experience, shells = game.BonusCurrency;
        Check(game.AcceptQuest(departure) && !game.AcceptQuest(departure) && !game.ClaimQuest() &&
            game.WorkRemaining(departure) == 120 && !game.AwaitingQuestAcceptance &&
            changes.SequenceEqual([(-1, 1, 0, false)]),
            "#17 reserves the freshly released grower and emits one departure after the model commits");
        var dispatched = game.Save();
        Check(FarmGame.TryLoad(Map, dispatched, justBefore, out var working) && working.MainQuestWorkingResidents == 1 &&
            working.AvailableResidentCount == 0 && working.WorkRemaining(justBefore) == 1 &&
            working.QuoteWorkRecall(justBefore) is { Shells: 1, RemainingSeconds: 0 } && !working.CanClaimQuest,
            "offline time running one millisecond before the deadline preserves both assignments");
        game.Update(0, deadline);
        game.Update(0, justBefore);
        Check(changes.SequenceEqual([(-1, 1, 0, false), (1, 0, 1, true)]) && game.EventProgress(ManorEvent.Whale) == 0 &&
            game.Experience == xp && game.BonusCurrency == shells && !game.DispatchResidents(deadline),
            "the deadline returns only the bakery worker once without paying out");

        Check(FarmGame.TryLoad(Map, dispatched, deadline, out var returned) && returned.NeedsSaveAfterLoad &&
            returned.MainQuestWorkingResidents == 0 && returned.AvailableResidentCount == 1 && returned.CanClaimQuest &&
            returned.Experience == xp && returned.BonusCurrency == shells,
            "a cold start at the deadline makes #17 claimable and saves the resident's return");
        Check(returned.ClaimQuest() && returned.Experience == xp + 2250 && !returned.ClaimQuest() &&
            returned.ActiveQuestId == 18 && returned.CanAcceptQuest && returned.BonusCurrency == shells + FarmGame.LevelShellReward(returned.Level) &&
            FarmGame.TryLoad(Map, returned.Save(), deadline, out var settled) && settled.ActiveQuestId == 18 && !settled.ClaimQuest() &&
            settled.Experience == xp + 2250 && settled.BonusCurrency == returned.BonusCurrency,
            "the offline reward pays the native experience once and leaves #18 waiting across another save");

        Check(FarmGame.TryLoad(Map, dispatched, departure, out var recalled), "reload the bakery for early recall");
        List<int> arrivals = [];
        recalled.MainQuestWorkersChanged += arrivals.Add;
        Check(recalled.QuoteWorkRecall(departure) is { Shells: 1 } quote && recalled.RecallWorkers(quote, departure) &&
            !recalled.RecallWorkers(quote, departure) && recalled.MainQuestWorkingResidents == 0 && recalled.CanClaimQuest &&
            recalled.Experience == xp && recalled.BonusCurrency == shells - 1 && recalled.AvailableResidentCount == 1,
            "paid recall releases only the bakery worker, charges once and leaves the reward unclaimed");
        recalled.Update(0, deadline);
        Check(arrivals.SequenceEqual([1]) && recalled.EventProgress(ManorEvent.Whale) == 0 &&
            FarmGame.TryLoad(Map, recalled.Save(), deadline, out var recalledFromSave) && recalledFromSave.CanClaimQuest &&
            recalledFromSave.BonusCurrency == shells - 1 && recalledFromSave.AvailableResidentCount == 1,
            "recall persists the same ready state and the original deadline cannot release another worker");
        Console.WriteLine("PASS bakery main quest #17 level gate, unavailable and deferred offers, concurrent residents, exact offline return, recall and one reward.");
    }

    private static void LateMainDispatch(DateTimeOffset start)
    {
        Check(ManorCatalog.Default.FindQuest(42) is
            { TakeLevel: 13, Action: "req_work", Quantity: 57600, Experience: 400, Story: 0, BonusCurrency: 0 } cleaning &&
            cleaning.Objects.SequenceEqual([1]), "#42 uses the original 16-hour cleaning shift and 400 XP");

        const int xp = 37_750;
        var template = FarmGame.CreateEstate(Map, start, [], startTutorial: true).Save();
        var game = TutorialQuestTests.LoadQuest(start, template, 46, xp, phase: 2, map: Map);
        game.ApplyIslandAccountChange(0, 2, 0);
        int shells = game.BonusCurrency, workers = game.AvailableResidentCount;
        Check(game.Level == 13 && game.ActiveQuest is
            { Action: "req_work", Quantity: 43200, Experience: 190, Story: 19, BonusCurrency: 0 } job &&
            job.Objects.SequenceEqual([1]) && game.CanAcceptQuest && game.AcceptQuest(start) &&
            game.AvailableResidentCount == workers - 1 && game.WorkRemaining(start) == 43200 && !game.CanClaimQuest,
            "accepting #46 reserves a resident for the original 12-hour drinks shop shift");

        byte[] departure = game.Save();
        var initial = game.QuoteWorkRecall(start)!.Value;
        var firstElapsed = start.AddMilliseconds(1);
        Check(initial is { QuestId: 46, Shells: 2, RemainingSeconds: 43200 } &&
            FarmGame.TryLoad(Map, departure, firstElapsed, out var paying) && paying.MainQuestWorkingResidents == 1 &&
            paying.QuoteWorkRecall(firstElapsed) is { Shells: 1, RemainingSeconds: 43199 } &&
            paying.RecallWorkers(initial, firstElapsed) && !paying.RecallWorkers(initial, firstElapsed) &&
            paying.CanClaimQuest && paying.AvailableResidentCount == workers && paying.BonusCurrency == shells - 1 &&
            paying.Experience == xp, "a resumed #46 charges the recalculated fee once and leaves its receipt pending");

        var deadline = start.AddHours(12);
        Check(FarmGame.TryLoad(Map, departure, deadline.AddMilliseconds(-1), out var waiting) && waiting.IsWorking &&
            waiting.QuoteWorkRecall(deadline.AddMilliseconds(-1)) is { Shells: 1, RemainingSeconds: 0 } &&
            FarmGame.TryLoad(Map, departure, deadline, out var returned) && returned.NeedsSaveAfterLoad &&
            returned.QuoteWorkRecall(deadline) == null && returned.CanClaimQuest && returned.AvailableResidentCount == workers &&
            returned.BonusCurrency == shells && returned.Experience == xp && returned.ClaimQuest() &&
            returned.ActiveQuestId == 47 && returned.AwaitingQuestAcceptance && !returned.CanAcceptQuest &&
            returned.Experience == xp + 190 && !returned.ClaimQuest() &&
            FarmGame.TryLoad(Map, returned.Save(), deadline, out var settled) && settled.ActiveQuestId == 47 &&
            settled.Experience == xp + 190 && settled.AvailableResidentCount == workers,
            "a cold start at the #46 deadline returns the worker for free and saves the single 190 XP claim before the level 14 offer");
        Console.WriteLine("PASS original #42 table and #46 twelve-hour price, paid and natural reload branches, one reward and the next level gate.");
    }
}
