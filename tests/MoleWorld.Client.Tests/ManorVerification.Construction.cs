using WindEngine.Input;
using System.Reflection;
using System.Buffers.Binary;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? ConstructionSession { get; init; }

    private void FinishBoughtWorksite(Tile site)
    {
        void Advance(long stamp)
        {
            testTime=DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(testTime.ToUnixTimeMilliseconds(),stamp));
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
        }
        var job=Game.ResidenceWorkers[site];
        Advance(job.OrderedAt+100);
        job=Game.ResidenceWorkers[site];
        Require(job.Route.Count>0 && job.ArrivesAt<long.MaxValue,"a resident took the purchased building order");
        Advance(job.ArrivesAt);
        job=Game.ResidenceWorkers[site];
        Require(job.EndsAt<long.MaxValue,"the site has its own running construction deadline");
        Advance(job.EndsAt);
        Require(Game.GetLand(site)==LandStage.Ready,"the paid building completed at its actual deadline");
    }

    private IEnumerable<bool> VerifyConstructionSpeedup(bool restart)
    {
        const int roomId = FarmGame.EngineeringRoomId;
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var item = ManorCatalog.Default.FindItem(roomId)!;
        var house = scene.InitialObjects.Single(o=>o.Id==5001).Site;
        testTime = new(2026, 1, 8, 8, 0, 0, TimeSpan.FromHours(8));
        string checkpoint = Path.Combine(runRoot, "construction-balances.txt");
        if (restart) testTime = testTime.AddDays(1).AddMinutes(1);
        else
        {
            // The existing house is grade one so the same estate can show the engineer unlocking its upgrade.
            var estate = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects.Select(o=>o.Id==5001?o with {BuildingState=4}:o));
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(estate, 23);
            Require(estate.BeginFishing() && estate.CompleteFishing(1, 207250), "prepare the level-18 estate");
            // The isolated save already has nine lifetime construction speedups. The real tenth unlocks medal 6.
            var history = typeof(FarmGame).GetField("medalCounters", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ((Dictionary<(int, int), int>)history.GetValue(estate)!)[(128, 3)] = 9;
            estate.UpdateAchievements(0);
            foreach (var previous in ManorAchievements.All) estate.ReadAchievement(previous.Id);
            Storage.UserData.Write("manor/home.bin", estate.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
        }

        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        if (InMainQuestDialog) { Key(KeyCode.Escape); base.OnUpdate(TimeSpan.Zero); yield return true; }
        if (InWiltWarning) { Key(KeyCode.Escape); yield return true; }
        Require(InManor && Game.ActiveQuestId == 23 && Game.Level == 18, "enter the original chapter-23 estate");
        IEnumerable<bool> CheckEngineeringWorker(Tile tile)
        {
            var foot = ToScreen(tile) + scene.BedFoot(tile) - scene.Center(tile);
            var worker = new Rect((int)foot.X - 57, (int)foot.Y - 119, 36, 52);
            int[] first = ReadFrame();
            // The engineering room holds the first pose for 15 of its 38 ticks.
            base.OnUpdate(TimeSpan.FromSeconds(.85));
            yield return true;
            int changed = Changed(first, ReadFrame(), worker);
            Require(changed > 30, $"engineering worker moves after {(restart ? "reload" : "completion")}: {changed} pixels");
        }
        if (restart)
        {
            long[] values = File.ReadAllLines(checkpoint).Select(long.Parse).ToArray();
            var built = new Tile((int)values[0], (int)values[1]);
            Require(Game.GetLand(built) == LandStage.Ready && Game.GetStructureId(built) == roomId &&
                Game.OwnedCount(roomId) == 1 && Game.GetConstructionQuote(built, testTime) == null &&
                Game.AchievementUnlockedAt(6)?.ToUnixTimeMilliseconds() == values[5] &&
                Game.Experience == values[2] && Game.Coins == values[3] && Game.BonusCurrency == values[4] &&
                Game.QuestProgress == 1 && Game.CanClaimQuest && Game.ResidentCount==values[6] &&
                Game.HousedResidentCount==values[7] && Game.AvailableResidentCount==values[6] &&
                Game.GetBuildingUpgradeOffer(house).Lock==BuildingUpgradeLock.None,
                "past the original construction deadline, the room, one medal, one fee and one pending quest reward survive");
            foreach (bool frame in CheckEngineeringWorker(built)) yield return frame;
            Key(KeyCode.Tab); yield return true;
            MatchScreenArt(Capture("quest-23-ready-on-restart"), "QuestXp", 454, 647, 8);
            Tap(new(893, 703)); yield return true;
            Require(Game.ActiveQuestId == 24 && Game.IsQuestCompleted(23) && Game.Experience == values[2] + 540 &&
                Game.Coins == values[3] && Game.BonusCurrency == values[4],
                "the player collects the separate 540 XP chapter reward exactly once after relaunch");
            Capture("quest-23-reward");
            Console.WriteLine($"Cold restart: room {built}, #6 original timestamp preserved; #23 earned 540 XP separately, now #24: XP={Game.Experience}, beans={Game.Coins}, shells={Game.BonusCurrency}.");
            yield break;
        }

        void At(long t)
        {
            testTime=DateTimeOffset.FromUnixTimeMilliseconds(t);
            base.OnUpdate(TimeSpan.FromSeconds(.02));
        }
        Require(item.Type==13 && item.Level==9 && item.CostGold==500 && item.BuildSeconds==86400 &&
            item.RewardExperience==80 && item.SizeX==6 && item.SizeY==6 && item.Field("need_farmer_to_build")==1 &&
            item.Field("accelerate_seconds_per_super_potato")==14400 && item.Field("game_id")==4,"original engineering room property");
        Require(!Game.AchievementUnlocked(6) && Game.QuestProgress == 0 && Game.OwnedCount(roomId) == 0,
            "the requested room and the builder medal have not yet been earned");
        int population=Game.ResidentCount,housed=Game.HousedResidentCount,openingGold=Game.Coins;
        Require(Game.GetBuildingUpgradeOffer(house).Lock==BuildingUpgradeLock.EngineeringRoom,
            "the grade-one starter house requires a finished engineering room for its first upgrade");
        int[] bare=ReadFrame();
        Tap(new(946, 711));
        SelectStoreItem(roomId); yield return true;
        Capture("01-engineering-shelf");
        Tap(new(266, 683));
        Require(Game.SelectedConstructionId == roomId && InManor, "select the engineering room on its normal shelf");
        var site = FindVisibleBuildSite();
        Vector2 Screen(Vector2 point)=>point-scene.Center(site)+ToScreen(site);
        Vector2 Foot()=>Screen(scene.BedFoot(site));
        if (PreviewTile is {} from && from!=site) DragBuilding(from,site); else Tap(ToScreen(site));
        yield return true;
        var confirm=EditToolRect(0);
        MatchScreenArt(Capture("02-engineering-location"),"EditConfirm",confirm.X,confirm.Y,8);
        Require(EditingObject && PreviewTile==site && Game.Coins==openingGold,"moving the preview preserves the player's beans");
        TapEditTool(0); yield return true;
        var paid=Game.ResidenceWorkers[site].OrderedAt;
        Require(Game.GetLand(site)==LandStage.Building && Game.Coins==openingGold-500 &&
            Game.AvailableResidentCount==population && Game.QuestProgress==0 && Game.OwnedCount(roomId)==0,
            "green confirmation charges the property before a worker is assigned or chapter 23 advances");
        var finished=content.Catalog.World(roomId)!.Value;
        MatchWaitingPreview(content,finished,Foot(),bare,Capture("03-paid-waiting"));
        At(paid+99); yield return true;
        Require(Game.ResidenceWorkers[site].Route.Count==0 && !ResidenceResidents.Any(r=>r.Site==site),"no worker before the 100 ms call");
        At(paid+100); yield return true;
        var job=Game.ResidenceWorkers[site];
        var initial=ResidenceResidents.Single(r=>r.Key==job.Key);
        Require(job.Route.Count>0 && job.StartedAt==long.MaxValue && Game.AvailableResidentCount==population-1 &&
            Game.GetConstructionQuote(site,testTime) is {ProgressPercent:0,RemainingSeconds:86400,Shells:6},
            "one resident is now walking; the engineering clock is still at a full day");
        long midpoint=job.DispatchedAt+(job.ArrivesAt-job.DispatchedAt)/2;
        At(midpoint); yield return true;
        var walking=ResidenceResidents.Single(r=>r.Key==job.Key);
        Require(walking.Action is 2 or 6 && Vector2.Distance(walking.Position,initial.Position)>3,
            "the assigned mole moves from its own position toward the room");
        var route=Capture("04-worker-dispatched");
        double age=(midpoint-paid-100)/1000d;
        float rise=(float)((1-Math.Abs(age/.8%2-1))*.2*finished.Source.Height);
        MatchDispatchClock(content,route,Foot()-new Vector2(0,finished.Source.Height*.5f+rise),age,.8,1,"Engineering room");
        MatchCandyClock(content,route,Screen(walking.Position)+new Vector2(20,-96),(midpoint-job.DispatchedAt)/1000d,true);
        byte[] savedOnRoute=Storage.UserData.Read("manor/home.bin")!;
        long archived=BinaryPrimitives.ReadInt64LittleEndian(savedOnRoute.AsSpan(5));
        Require(archived>=paid && archived<job.ArrivesAt && FarmGame.TryLoad(scene.Map,savedOnRoute,testTime,out var fromDisk) &&
            fromDisk.GetConstructionQuote(site,testTime)?.StartedAtMs==archived && Game.ResidenceWorkers[site].StartedAt==long.MaxValue,
            "ordinary save gives the archived building a clock and leaves the live worker in transit");
        File.WriteAllBytes(Path.Combine(runRoot,"engineering-before-arrival.bin"),savedOnRoute);
        Tap(ToScreen(site)); yield return true;
        Require(InConstructionInfo && Game.GetConstructionQuote(site,testTime) is {RemainingSeconds:86400,ProgressPercent:0},
            "before arrival the purchased room opens its original full-day quote");
        At(job.ArrivesAt); yield return true;
        Require(InConstructionInfo && Game.GetConstructionQuote(site,testTime)?.StartedAtMs==job.ArrivesAt &&
            Game.ResidenceWorkers[site].EndsAt==job.ArrivesAt+86400000L,"the worker's actual arrival starts the 24-hour construction");
        Tap(new(979,44)); yield return true;
        for(int i=0;i<30;i++){testTime=testTime.AddMilliseconds(120);base.OnUpdate(TimeSpan.FromSeconds(.12));}
        yield return true;
        var builder=ResidenceResidents.Single(r=>r.Key==job.Key);
        Require(builder.Action==7 && Vector2.Distance(builder.Position,job.Target)<1 &&
            Vector2.Distance(job.Target,scene.BedFoot(site)+new Vector2(30,-15))<1,"the 6x6 engineering worker hammers at its only original work point");
        var onSite=Capture("05-on-site-hammer");
        MatchActorFrame(content,onSite,Screen(builder.Position),"Actor_mole_data","Actor_mole",[7]);
        var early=content.Catalog.Worksite(item,0)!.Value;
        var cut=early.Source; cut.Width/=2; cut.Height=cut.Height*2/3;
        MatchScreenArt(onSite,early.Id,(int)MathF.Round(Foot().X-early.Source.Width*.5f),(int)MathF.Round(Foot().Y-early.Source.Height),8,cut);
        At(job.ArrivesAt+5*3600000L);
        yield return true;
        var quote = Game.GetConstructionQuote(site, testTime);
        Require(quote is { ObjectId: roomId, DurationSeconds: 86400, RemainingSeconds: 68400, Shells: 5,
                ProgressPercent: 20, CanInspect: true, CanRemoveBridge: false } &&
            Game.GetLand(site) == LandStage.Building && Game.QuestProgress == 0, "19 hours remain, priced at five shells");
        int beans = Game.Coins, xp = Game.Experience, shells = Game.BonusCurrency, workers = Game.AvailableResidentCount;
        Capture("engineering-room-under-construction");
        Tap(ToScreen(site)); yield return true;
        Require(InConstructionInfo && !InConstructionPrompt, "click the actual worksite to open its original progress card");
        int[] panel = Capture("construction-progress");
        MatchScreenArt(panel, "FieldQuick", 710, 627, 8);
        Tap(new(776, 679)); yield return true;
        Require(InConstructionPrompt && Game.BonusCurrency == shells, "the price confirmation is free to open");
        int[] confirmed = Capture("construction-payment");
        MatchScreenArt(confirmed, "TravelConfirm", 386, 438, 8);
        MatchScreenArt(confirmed, "TravelCancel", 551, 438, 8);
        Tap(new(612, 464)); yield return true;
        Require(!InConstructionPrompt && Game.GetConstructionQuote(site, testTime) == quote &&
            Game.QuestProgress == 0 && !Game.AchievementUnlocked(6) && Game.AvailableResidentCount == workers &&
            Game.BonusCurrency == shells && Game.Experience == xp && Game.Coins == beans,
            "cancelling keeps the quote, worker and balances unchanged");
        if (!InConstructionInfo) { Tap(ToScreen(site)); yield return true; }
        Tap(new(776, 679)); yield return true;
        Require(InConstructionPrompt, "the worksite offers the same quoted price again");
        Tap(new(447, 464));
        long quick=testTime.ToUnixTimeMilliseconds();
        At(quick+499);
        yield return true;
        Require(Game.GetLand(site)==LandStage.Building && Game.OwnedCount(roomId)==0 && Game.QuestProgress==0 &&
            Game.AvailableResidentCount==workers && Game.GetConstructionQuote(site,testTime)==null &&
            Game.ResidenceWorkers[site].EndsAt==quick+500 && Game.Coins==beans+2000 && Game.Experience==xp+1000 &&
            Game.BonusCurrency==shells-5+1,"the five-shell confirmation and its tenth-use medal precede the separate building reward");
        Capture("06-paid-at-499ms");
        At(quick+500); yield return true;
        var medal = Game.AchievementUnlockedAt(6);
        Require(!InConstructionInfo && !InConstructionPrompt && Game.GetLand(site) == LandStage.Ready &&
            Game.GetConstructionQuote(site, testTime) == null && Game.OwnedCount(roomId) == 1 &&
            Game.AvailableResidentCount == workers + 1 && Game.QuestProgress == 1 && Game.CanClaimQuest &&
            !Game.IsQuestCompleted(23) && medal?.ToUnixTimeMilliseconds()==quick &&
            Game.ResidentCount==population && Game.HousedResidentCount==housed && LastResidenceBirth==null &&
            !ResidenceResidents.Any(r=>r.Key==job.Key) && Game.GetBuildingUpgradeOffer(house).Lock==BuildingUpgradeLock.None &&
            Game.Experience == xp + 86 + 1000 && Game.Coins == beans + 2000 && Game.BonusCurrency == shells - 5 + 1,
            $"one room, one worker, 86 build XP and the separate builder medal: {xp}->{Game.Experience} XP, {beans}->{Game.Coins} beans, {shells}->{Game.BonusCurrency} shells");
        var done=Capture("completed-engineering-room");
        MatchMapAmount(content,done,Foot()-new Vector2(18,90),"FieldXp","+86");
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        foreach (bool frame in CheckEngineeringWorker(site)) yield return frame;
        Tap(ToScreen(site)); yield return true;
        Require(InArcadeRoom && Game.ArcadeRoomGame(site)==4,"the finished engineering room opens its original stump-game room");
        Capture("07-engineering-room-opens");
        Key(KeyCode.Escape); yield return true;
        File.WriteAllLines(checkpoint, [site.X.ToString(), site.Y.ToString(), Game.Experience.ToString(),
            Game.Coins.ToString(), Game.BonusCurrency.ToString(), medal.GetValueOrDefault().ToUnixTimeMilliseconds().ToString(),
            population.ToString(),housed.ToString()]);
        Console.WriteLine($"Paid at {paid}, archived {archived}, called +{job.DispatchedAt-paid}ms, " +
            $"arrived +{job.ArrivesAt-paid}ms. Worker moved {Vector2.Distance(walking.Position,initial.Position):F1}px; " +
            $"0.499s unfinished, 0.500s finished. Residents {population}, housed {housed} both unchanged. Upgrade and game room 4 unlocked.");
        Console.WriteLine($"Built 13001 at {site}; 19h of 24h remained, cancel kept {shells} shells, confirm cost 5. Builder #6 granted 1000 XP/2000 beans/1 shell. XP {xp}->{Game.Experience}, beans {beans}->{Game.Coins}, shells {shells}->{Game.BonusCurrency}, workers {workers}->{Game.AvailableResidentCount}. #23 ready (1/1).");
    }
}
