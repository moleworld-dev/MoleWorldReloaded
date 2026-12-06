using MoleWorld.Simulation;

internal static class ReminderTests
{
    internal static void Run(DateTimeOffset clock)
    {
        var now = clock.AddMilliseconds(793).ToOffset(TimeSpan.FromHours(8));
        Tile first = new(3, 3), second = new(8, 5);
        var map = new FarmMap(15, 12, new(1, 1), [first, second]);
        InitialEstateObject Spinach(Tile tile, int age) => new(tile, FarmGame.LandId, FarmGame.SpinachId, 4, age);
        FarmGame Estate(params InitialEstateObject[] rows) => FarmGame.CreateEstate(map, now, rows);
        ManorReminder Back(DateTimeOffset left) => new("seven-day-return", left.ToUniversalTime().AddDays(7), "菩提大伯和梅森都很想你，快去看看他们吧！");
        void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException(message);
        }

        var fields = Estate(Spinach(second, 0), Spinach(first, 0));
        var save = fields.Save();
        var mature = new ManorReminder("crop-mature", now.AddSeconds(10), "你种植的菠菜已经成熟了！快去享受收获的乐趣吧！不要错过时机，让辛苦种植的作物烂在地里哦～", first);
        var wither = new ManorReminder("crop-wither", now.AddSeconds(280), "你种植的菠菜要枯萎了哦！快去抢收吧！不要错过时机，让辛苦种植的作物烂在地里哦～", first);
        Check(fields.PlanReminders(now, 15).SequenceEqual([mature, Back(now)]) && mature.ActionText == "现在就去" &&
            wither.ActionText == "查看", "earliest real spinach, native body, crop position and action");
        Check(fields.PlanReminders(now, 13).SequenceEqual([Back(now)]), "disabled earliest type does not promote wilt");
        Check(FarmGame.TryLoad(map, save, now, out fields) && fields.PlanReminders(now, 2).SequenceEqual([mature, Back(now)]),
            "identical crop ties keep the same field and time across reload");
        var restoredSave = fields.Save();
        foreach (byte mask in new byte[] {0, 1, 8, 128})
            Check(fields.PlanReminders(now, mask).SequenceEqual([Back(now)]), $"independent return and raw mask {mask}");
        var justBefore = now.AddSeconds(10).AddMilliseconds(-1);
        Check(fields.PlanReminders(justBefore, 15)[0] == mature, "one millisecond before maturity");
        var atMaturity = now.AddSeconds(10);
        Check(fields.PlanReminders(atMaturity, 15).SequenceEqual([wither, Back(atMaturity)]), "mature crop selects the warning");
        var warning = now.AddSeconds(280);
        Check(fields.PlanReminders(warning.AddMilliseconds(-1), 4)[0] == wither &&
            fields.PlanReminders(warning, 4).SequenceEqual([Back(warning)]), "strict 30-second warning cut-off");
        var wilted = now.AddSeconds(310);
        Check(fields.PlanReminders(wilted, 15).SequenceEqual([Back(wilted)]), "fully wilted crop is absent");
        Check(restoredSave.SequenceEqual(fields.Save()), "planning at future times never advances the saved simulation");
        fields.Update(0, atMaturity);
        Check(fields.PlanReminders(now, 15).SequenceEqual([wither, Back(now)]), "system clock rollback keeps crop phase, but seven days use departure time");

        var tied = Estate(Spinach(first, 275), Spinach(second, 5));
        Check(tied.PlanReminders(now, 15)[0] is { Id: "crop-mature", CropTile: var chosen } && chosen == second, "maturity precedes simultaneous wilt");
        Check(tied.PlanReminders(now, 4).SequenceEqual([Back(now)]), "no alternate crop after disabled tie winner");
        var expired = Estate(Spinach(first, 281), Spinach(second, 0));
        Check(expired.PlanReminders(now,15).SequenceEqual([Back(now)]), "already-passed earliest warning is dropped without promoting another field");
        var fruit = Estate(new InitialEstateObject(second, FarmGame.NurseryId, 1101, 4, 0));
        var fruitNotice = fruit.PlanReminders(now, 15)[0];
        Check(fruitNotice.CropTile == second && fruitNotice.Text.Contains("香蕉") && fruitNotice.Due == now.AddHours(12), "orchard crop uses its own name, duration and site");

        var cropAndJob = Estate(new InitialEstateObject(first, FarmGame.LandId, 3008, 4, 0)); // Pumpkin matures in 600s.
        Check(cropAndJob.EnrollWhaleEvent(now) && cropAndJob.StartEventQuest(ManorEvent.Whale,now) &&
            cropAndJob.PlanReminders(now,15)[0].Id == "crop-mature" && cropAndJob.PlanReminders(now,8).Count == 1, "maturity wins its tie with a returning resident");
        cropAndJob = Estate(new InitialEstateObject(first, FarmGame.LandId, 3003, 4, 270)); // Potato warning at +600s.
        Check(cropAndJob.EnrollWhaleEvent(now) && cropAndJob.StartEventQuest(ManorEvent.Whale,now) &&
            cropAndJob.PlanReminders(now.AddMinutes(1),15)[0].Id == "crop-wither", "wilt wins its tie with a returning resident");

        // Quest 7 is the original one-Mole, 10-second main dispatch. TimeQuest 1 needs two Moles for ten minutes.
        var work = LivestockTests.FundedProfile(map, now, quest: 7);
        Check(work.EnrollWhaleEvent(now) && work.StartEventQuest(ManorEvent.Whale,now) && work.DispatchResidents(now), "start both real dispatches");
        var mole = new ManorReminder("resident-return", now.AddSeconds(10), "派出的摩尔完成任务回来了哦!");
        Check(work.PlanReminders(now, 8).SequenceEqual([mole, Back(now)]) && work.PlanReminders(now, 6).SequenceEqual([Back(now)]),
            "main dispatch uses its persisted start and its own mask");
        Check(FarmGame.TryLoad(map,work.Save(),now,out work) && work.PlanReminders(now,15)[0] == mole, "both dispatch clocks persist");
        Check(work.PlanReminders(atMaturity,15)[0] == mole with { Due = now.AddMinutes(10) }, "completed main dispatch falls back to active TimeQuest");
        var last = now.AddMinutes(10);
        Check(work.PlanReminders(last,15).SequenceEqual([Back(last)]), "both returned jobs are absent at the exact deadline");
        var longerJob = ManorCatalog.Default.Quests.First(q => q.Action == "req_work" && q.Objects.SequenceEqual([1]) && q.Quantity > 600);
        work = LivestockTests.FundedProfile(map, now, quest: longerJob.Id);
        Check(work.EnrollWhaleEvent(now) && work.StartEventQuest(ManorEvent.Whale,now) && work.DispatchResidents(now) &&
            work.PlanReminders(now,15)[0].Due == now.AddSeconds(longerJob.Quantity), "valid main dispatch wins even if the seasonal return is sooner");
        var club = Estate(new InitialEstateObject(first, 3211, 0, 4, 0));
        Check(club.BeginFishing() && club.CompleteFishing(1,100_000) && club.StartEventQuest(ManorEvent.Club, now) &&
            club.ClaimEventQuest(ManorEvent.Club, now) && club.StartEventQuest(ManorEvent.Club, now) &&
            club.EventWorkRemaining(ManorEvent.Club) > 0 && club.PlanReminders(now,15).SequenceEqual([Back(now)]),
            "the separate VipQuest dispatch does not enter the original TimeQuest callback");
        Console.WriteLine("Manor reminders passed. Verified crop sites, save/load, native text, masks, ties, exact deadlines, clock rollback, main/seasonal dispatch and the independent seven-day reminder.");
    }
}
