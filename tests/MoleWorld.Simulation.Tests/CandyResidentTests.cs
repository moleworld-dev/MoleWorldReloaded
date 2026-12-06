using MoleWorld.Simulation;

internal static class CandyResidentTests
{
    private static readonly FarmMap Map = new(18,14,new(3,6),[],[new(7,6)]);
    private static readonly Tile Site = new(9,6), Adjacent = new(8,6);
    private static DateTimeOffset At(long milliseconds) => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static FarmGame Load(byte[] bytes, DateTimeOffset at)
    {
        Check(FarmGame.TryLoad(Map,bytes,at,out var farm),"load persisted candy residents");
        return farm;
    }

    private static FarmGame Stock(DateTimeOffset now, int quantity = 4)
    {
        var game = new FarmGame(Map, now);
        var stock = (Dictionary<int, int>)typeof(FarmGame)
            .GetField("candies", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(game)!;
        for (int id = 1201; id <= 1208; id++) stock.Add(id, quantity);
        return game;
    }

    internal static void RunQuestPlacement(DateTimeOffset now)
    {
        Tile house = new(22, 14), banana1 = new(10, 13), banana2 = new(15, 13), ground = new(9, 7);
        var map = new FarmMap(36, 24, new(5, 6), [house, banana1, banana2]);
        var estate = FarmGame.CreateEstate(map, now, [new(house, FarmGame.CandyHouseId, 0, 4, 0),
            new(banana1, FarmGame.NurseryId, 1101, 4, 43200), new(banana2, FarmGame.NurseryId, 1101, 4, 43200)], startTutorial: true);
        var game = TutorialQuestTests.LoadQuest(now, estate.Save(), 320, 13_894_250, phase: 2, map: map);
        Check(game.Level == 42 && game.AcceptQuest(now) && game.EnterCandyHouse() && game.MixCandy([1101, 1102]) == 1201,
            "accept #320 and finish the introductory candy");
        foreach (Tile tree in new[] { banana1, banana2 })
        {
            Check(game.Click(tree, now), "harvest the bananas for the next recipe");
            game.Update(60, now);
        }
        Check(game.MixCandy([1101, 1105], new Random(7)) == 1205 && game.CandyCount(1205) == 1 && !game.CanClaimQuest,
            "making cheer candy leaves it on the shelf without feeding a resident");
        Check(!game.PlaceWaitingCandy(1205, house, now) && game.CandyCount(1205) == 1 && !game.CanClaimQuest,
            "an occupied tile preserves the candy and the quest");
        byte[] shelf = game.Save();
        foreach (bool waiting in new[] { false, true })
        {
            Check(FarmGame.TryLoad(map, shelf, now, out game), "reload the stocked shelf");
            int xp = game.Experience;
            bool placed = waiting ? game.PlaceWaitingCandy(1205, ground, now) : game.DropCandy(1205, ground, now, map.Spawn);
            Check(placed && game.CandyCount(1205) == 0 && game.CanClaimQuest && game.Experience == xp,
                "confirming the ground placement qualifies before a waiting or assigned resident eats");
            Check(FarmGame.TryLoad(map, game.Save(), now, out game) && game.ClaimQuest() && game.Experience == xp + 800 &&
                game.ActiveQuestId == 321 && !game.ClaimQuest(), "one saved quest receipt leads to the telephone booth");
        }
        Console.WriteLine("PASS #320 cheer candy: harvest, mix, confirm placement, save and claim once before eating.");
    }

    internal static void Run(DateTimeOffset now)
    {
        RunQuestPlacement(now);
        var inventory = Stock(now);
        inventory.AddNeighborFriend("neighbor4");
        inventory.SetGoldenIslandSave("{\"岛\":\"海岛\"}");
        byte[] stock = inventory.Save();
        CheckWaiting(stock,now);
        CheckPenguinMedal(now);
        var game = Load(stock,now);
        Check(game.CandyCount(1201)==4 && game.IsNeighborFriend("neighbor4") &&
            game.GoldenIslandSave!.Contains("海岛"),"current inventory and embedded region");
        Check(!game.DropCandy(1201,new(7,6),now,Map.Spawn) && !game.DropCandy(1201,Site,now,new(-1,6)) &&
            game.CandyCount(1201)==4, "invalid resident or blocked target preserves stock");
        var isolated = new FarmMap(18,14,Map.Spawn,[],Enumerable.Range(0,14).Select(y=>new Tile(8,y)));
        Check(FarmGame.TryLoad(isolated,stock,now,out var split) && !split.DropCandy(1201,Site,now,Map.Spawn) &&
            split.CandyCount(1201)==4,"unreachable real resident does not consume candy");
        Check(game.DropCandy(1201,Site,now,Map.Spawn),"route selected around blocked cell");
        var order=game.CandyDrops[Site];
        Check(order.Route[0]==Map.Spawn && order.Route.Count>2 && !order.Route.Contains(new Tile(7,6)) &&
            !order.Route.Contains(Site) && order.EatsAt-order.StartsEatingAt==4292 && game.IsWalkBlocked(Site) &&
            !game.DropCandy(1204,Site,now,Adjacent) && game.AvailableResidentCount==2,"shared-edge approach, 103 chew ticks, reserved worker");
        game=Load(game.Save(),At(order.StartsEatingAt));
        Check(game.CandyDrops[Site].Route.SequenceEqual(order.Route) && game.Experience==0,"route and arrival survive restart");
        var awards = new List<(Tile,int,int)>();
        game.CandyEaten += (tile,id,xp)=>awards.Add((tile,id,xp));
        game.Update(0,At(order.EatsAt-1));
        Check(game.Experience==0 && awards.Count==0,"no XP before final chewing tick");
        game.Update(0,At(order.EatsAt));
        game.Update(0,At(order.EatsAt));
        Check(awards.SequenceEqual([(Site,1201,1000)]) && game.Experience==1000 && !game.CandyDrops.ContainsKey(Site) &&
            game.CandyJourneys.Single().Value.Eaten && !game.IsWalkBlocked(Site),"single XP, eat event and free ground during penguin smoke");
        game=Load(game.Save(),At(order.EffectEndsAt));
        var penguin=game.CandyForms.Single();
        Check(penguin.Key==order.Key && penguin.Id==1301 && penguin.Mobile && game.AvailableResidentCount==2 &&
            penguin.EndsAt-penguin.StartedAt==21600000 && game.ActivePets.Count==0,"independent six-hour form");
        long revision=game.Revision;
        Check(game.UpdateCandyFormPosition(penguin.Key,Adjacent) && game.Revision==revision && game.CandyPositionRevision==1 &&
            !game.UpdateCandyFormPosition(penguin.Key,new(1,1)) && game.CandyPositionRevision==1,"completed mobile step uses coalesced save signal");
        game=Load(game.Save(),At(penguin.StartedAt));
        Check(game.CandyForms.Single().Position==Adjacent && game.CandyForms.Single().Site==Site &&
            game.DropCandy(1201,Site,At(penguin.StartedAt),Adjacent), "cold position and second candy at same origin");
        var second=game.CandyDrops[Site];
        game.Update(0,At(second.EffectEndsAt));
        Check(game.CandyForms.Select(f=>f.Key).Distinct().Count()==2 && game.Experience==2000 && game.AvailableResidentCount==1,
            "identical simultaneous forms retain separate workers and timers");
        game=Load(game.Save(),At(penguin.EndsAt));
        Check(game.CandyForms.Single().Key==second.Key && game.Experience==2000,"first mobile worker released exactly at its deadline");
        game=Load(game.Save(),now.AddYears(1));
        Check(game.CandyForms.Count==0 && game.AvailableResidentCount==3 && game.Experience==2000,"late return without pet gifts or extra XP");

        foreach (var (candy,form,action,ms) in new[] { (1202,0,19,12500),(1203,1302,-1,334),(1204,0,18,3334),
                 (1205,0,16,9375),(1206,0,17,6250),(1207,1303,-1,334),(1208,1304,-1,334) })
        {
            game=Load(stock,now);
            Check(game.DropCandy(candy,Site,now,Adjacent,flipped:true),"place mirrored candy "+candy);
            order=game.CandyDrops[Site];
            Check(FarmGame.CandyExpressionAction(candy)==action && order.EffectEndsAt-order.EatsAt==ms,"native expression ticks "+candy);
            game=Load(game.Save(),At(order.EatsAt));
            int xp=ManorCatalog.Default.FindItem(candy)!.RewardExperience;
            Check(game.Experience==xp && game.AvailableResidentCount==2 && game.CandyJourneys.Single().Value is { Eaten:true, Flipped:true },
                "offline chew paid once with original flip");
            if (form==0)
            {
                Check(game.DropCandy(1201,Site,At(order.EatsAt),Adjacent) && game.CandyJourneys.Count()==2,
                    "expression frees tile for another real resident");
                game=Load(game.Save(),At(order.EffectEndsAt-1));
                Check(game.CandyJourneys.Any(p=>p.Value.Key==order.Key),"expression continues across cold reopen");
                game.Update(0,At(order.EffectEndsAt));
                Check(!game.CandyJourneys.Any(p=>p.Value.Key==order.Key) && game.AvailableResidentCount==2,"expression releases exactly its own worker");
                continue;
            }
            game=Load(game.Save(),At(order.EffectEndsAt));
            var actor=game.CandyForms.Single();
            Check(actor.Id==form && actor.Flipped && Load(game.Save(),At(actor.StartedAt)).CandyForms.Single().Flipped &&
                game.IsWalkBlocked(Site)==!actor.Mobile && !game.BuyPet(form),"flip retained by the form across saves; separate from pet inventory");
            if (!actor.Mobile)
            {
                Check(!game.UpdateCandyFormPosition(actor.Key,Adjacent) && !game.CanPreviewPlacement(null,Site,7001,false,false) &&
                    !game.DropCandy(1202,Site,At(actor.EndsAt-1),Adjacent),"statue protects its tile and has no premature return");
                game.Update(0,At(actor.EndsAt));
                Check(!game.IsWalkBlocked(Site) && game.CandyForms.Count==1 && game.AvailableResidentCount==2,
                    "outgoing smoke frees tile before worker");
                game=Load(game.Save(),At(actor.ReleasedAt-1));
            }
            game.Update(0,At(actor.ReleasedAt));
            Check(game.AvailableResidentCount==3 && game.CandyForms.Count==0 && game.Experience==xp,"form expires without additional gift");
        }
        game=Load(stock,now);
        game.ApplyIslandAccountChange(0,10,361850);
        Check(game.BuyBoostCard(20201,now),"activate experience card");
        int baseline=game.Experience;
        Check(game.DropCandy(1201,Site,now,Adjacent),"offline candy");
        game=Load(game.Save(),now.AddDays(8));
        Check(game.NeedsSaveAfterLoad && game.Experience==baseline+1200 && game.CandyForms.Count==0 &&
            game.AvailableResidentCount==3, "long offline payout uses card at meal time and requests durable settlement");
        var sameTime=Load(game.Save(),now.AddDays(8));
        Check(!sameTime.NeedsSaveAfterLoad && sameTime.Experience==game.Experience,
            "already committed XP does not replay or request another immediate save");
        game=Load(stock,now);
        game.ApplyIslandAccountChange(0,0,int.MaxValue-25);
        int actual=-1;
        game.CandyEaten+=(_,_,xp)=>actual=xp;
        Check(game.DropCandy(1206,Site,now,Adjacent),"candy before experience cap");
        game.Update(0,At(game.CandyDrops[Site].EatsAt));
        Check(actual==25 && game.Experience==int.MaxValue,"XP popup matches the actual saturated ledger delta");
        Console.WriteLine("Candy residents passed: waiting with zero workers or no accessible route, delayed assignment, eight foods, original timings, offline receipts and current saves.");
    }

    private static void CheckWaiting(byte[] stock,DateTimeOffset now)
    {
        var farm=Load(stock,now);
        Tile[] busy=[new(3,5),new(4,7),new(5,7)];
        foreach (var spot in busy) Check(farm.DropCandy(1202,spot,now,Map.Spawn),"reserve one available resident");
        int quantity=farm.CandyCount(1204);
        Check(farm.AvailableResidentCount==0 && !farm.DropCandy(1204,Site,now,Adjacent) &&
            farm.PlaceWaitingCandy(1204,Site,now,flipped:true) && farm.AvailableResidentCount==0 && farm.CandyCount(1204)==quantity-1 &&
            !farm.PlaceWaitingCandy(1204,Site,now) && !farm.AssignWaitingCandy(Site,Adjacent,now),"zero residents permits placement, not dispatch or duplicate payment");
        var waiting=farm.WaitingCandies[Site];
        farm=Load(farm.Save(),now.AddDays(7));
        Check(farm.WaitingCandies[Site]==waiting && farm.CandyForms.Count==0 && !farm.CandyJourneys.Any() &&
            farm.AvailableResidentCount==3 && farm.Experience==6000 && farm.IsWalkBlocked(Site) && farm.CandyCount(1204)==quantity-1 &&
            !farm.CanPreviewPlacement(null,Site,7001,false,false),"unclaimed ground candy persists without work, XP or inventory effects");
        var later=now.AddDays(7).AddMinutes(2);
        Check(farm.AssignWaitingCandy(Site,Adjacent,later) && !farm.AssignWaitingCandy(Site,Adjacent,later) &&
            farm.CandyCount(1204)==quantity-1 && farm.WaitingCandies.Count==0 && farm.AvailableResidentCount==2,"later claim reserves precisely one resident and no second sweet");
        var job=farm.CandyDrops[Site];
        Check(job.Key==waiting.Key && job.Id==waiting.Id && job.DroppedAt==waiting.DroppedAt && job.Flipped && waiting.Flipped &&
            job.CalledAt==later.ToUnixTimeMilliseconds()+FarmGame.CandyCallMilliseconds &&
            job.EatsAt==job.CalledAt+FarmGame.CandyEatingMilliseconds,"original identity and new arrival clock");
        farm=Load(farm.Save(),At(job.EatsAt-1));
        Check(farm.Experience==6000 && farm.CandyDrops[Site].CalledAt==job.CalledAt,"restart in delayed chew");
        farm.Update(0,At(job.EatsAt));
        Check(farm.Experience==6500 && !farm.AssignWaitingCandy(Site,Adjacent,At(job.EatsAt)) &&
            Load(farm.Save(),later.AddDays(1)).Experience==6500,"single payout after delayed chewing");

        var barrier=new FarmMap(18,14,Map.Spawn,[],Enumerable.Range(0,14).Select(y=>new Tile(6,y)));
        Check(FarmGame.TryLoad(barrier,stock,now,out var split) && split.PlaceWaitingCandy(1201,Site,now) &&
            !split.CandyReachableFloors(Site).Contains(Map.Spawn) && split.CandyReachableFloors(Site).Contains(Adjacent) &&
            !split.AssignWaitingCandy(Site,Map.Spawn,now) && split.AvailableResidentCount==3 &&
            split.IsWalkBlocked(Site) && split.CandyDrops.Count==0,"failed route leaves a physical candy for later");
        Check(FarmGame.TryLoad(barrier,split.Save(),later,out split) && split.WaitingCandies.Count==1 &&
            split.Experience==0 && split.AssignWaitingCandy(Site,Adjacent,later),"an arriving worker on the accessible bank can claim after relaunch");

    }

    private static void CheckPenguinMedal(DateTimeOffset now)
    {
        var farm = Stock(now, 22);
        farm.ApplyIslandAccountChange(0, 100, 0);
        for (int i = 0; i < 17; i++) Check(farm.RecruitResident(), "stock the test estate with twenty residents");
        void Penguin()
        {
            Check(farm.DropCandy(1201,Site,now,Adjacent),"feed a free resident");
            now=At(farm.CandyDrops[Site].EffectEndsAt);
            farm.Update(0,now);
            farm.UpdateAchievements(0);
        }
        Penguin();
        now=At(farm.CandyForms.Single().ReleasedAt);
        farm.Update(0,now);
        for (int i=0;i<19;i++) Penguin();
        Check(farm.CandyForms.Count==19 && !farm.AchievementUnlocked(37),"twenty historical penguins only count as nineteen on this map");
        int notifications=0;
        farm.MedalAwarded+=id=>{if(id==37)notifications++;};
        int xp=farm.Experience,coins=farm.Coins,shells=farm.BonusCurrency;
        Penguin();
        Check(farm.CandyForms.Count==20 && farm.AchievementUnlocked(37) && notifications==1 &&
            farm.Experience==xp+1500 && farm.Coins==coins+1000 && farm.BonusCurrency==shells+1,
            "twenty simultaneous penguins award medal 37, 500 XP, 1000 coins and one shell in addition to the meal");
        farm.UpdateAchievements(0);
        farm=Load(farm.Save(),now.AddDays(1));
        farm.UpdateAchievements(0);
        Check(farm.AchievementUnlocked(37) && farm.CandyForms.Count==0 && notifications==1 && farm.Experience==xp+1500 &&
            farm.Coins==coins+1000 && farm.BonusCurrency==shells+1,"achievement remains paid after every penguin returns");
    }
}
