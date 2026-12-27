using WindEngine.Input;
using System.Buffers.Binary;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? ResidenceConstructionSession { get; init; }

    private IEnumerable<bool> VerifyResidenceConstruction(bool cold)
    {
        const int house = 5001;
        var item = ManorCatalog.Default.FindItem(house)!;
        Require(item.Type == 5 && item.Level == 2 && item.Field("need_farmer_to_build") == 1 &&
            item.CostGold == 30 && item.BuildSeconds == 120 && item.RewardExperience == 15,
            "the red pointed house requires one worker, thirty beans, and two minutes of construction");
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        using var sources = JsonDocument.Parse(art.Data("Manor_shop_art"));
        var construction = sources.RootElement.GetProperty("construction");
        var early = CatalogArt.Parse(construction.GetProperty("3_1"));
        var late = CatalogArt.Parse(construction.GetProperty("3_2"));
        var finished = art.Catalog.World(house)!.Value;
        string receipt = Path.Combine(runRoot,"red-house-balances.txt");
        string stored = Path.Combine(runRoot,"red-house-before-worker-arrives.bin");
        long[] record = cold ? File.ReadAllLines(receipt).Select(long.Parse).ToArray() : [];
        testTime = new(2026,1,8,12,0,0,TimeSpan.FromHours(8));
        if (cold)
        {
            Storage.UserData.Write("manor/home.bin", File.ReadAllBytes(stored));
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(2));
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(record[2]+60000);
        }
        else
        {
            // Start with the original three-person estate already at chapter 4 and level 2.
            var initial = FarmGame.CreateEstate(scene.Map,testTime,scene.InitialObjects);
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(initial,4);
            typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(initial,60);
            initial.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) initial.ReadAchievement(medal.Id);
            Storage.UserData.Write("manor/home.bin",initial.Save());
            Storage.UserData.Write("manor/home-level.bin",BitConverter.GetBytes(initial.Level));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        Require(InManor && Game.Level == 2 && Game.ActiveQuestId == 4, "enter the home estate with the active red house quest");
        Tile site = cold ? new Tile((int)record[0],(int)record[1]) : new Tile[] { new(95,18), new(94,18), new(94,20) }
            .First(t=>Game.CanPreviewPlacement(null,t,house,false,false));
        Vector2 ScreenFoot(Vector2 world) => world - scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
        Vector2 Foot() => ScreenFoot(scene.BedFoot(site));
        void At(long t)
        {
            testTime=DateTimeOffset.FromUnixTimeMilliseconds(t);
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
        }
        void CheckFrame(int[] pixels,ArtRegion region)
        {
            Vector2 foot=Foot();
            Rect area=region.Source;
            // The foreground worker at the right front of this 3×3 home does not occlude the upper-left scaffold.
            area.Width=area.Width/2;
            area.Height=area.Height*2/3;
            MatchScreenArt(pixels,region.Id,(int)MathF.Round(foot.X-region.Source.Width*.5f),
                (int)MathF.Round(foot.Y-region.Source.Height),8,area);
        }
        Tile CheckBirth()
        {
            var birth=LastResidenceBirth ?? throw new InvalidOperationException("the completed residence did not spawn its resident");
            // Original setAreas key 1: (950,350,950,600), transformed into the home scene and snapped to a diamond cell.
            Require(Game.ResidentBornAreaKey==1 && birth.House==site &&
                birth.Position==scene.Center(birth.BornTile)+new Vector2(0,scene.TileHeight*.5f) &&
                birth.Position.X is >=2000 and <=3010 && birth.Position.Y is >=145 and <=775 &&
                !Game.IsWalkBlocked(birth.BornTile) && !Game.Map.Footprint(site,item,false).Contains(birth.BornTile),
                "the new resident starts on a walkable cell inside the original village birth area");
            return birth.BornTile;
        }
        if (cold)
        {
            long due = record[2]+120000;
            var quote = Game.GetConstructionQuote(site,testTime);
            Require(Game.GetLand(site) == LandStage.Building && quote is {RemainingSeconds:60} &&
                quote.Value.StartedAtMs == record[2] && Game.ResidenceWorkers.ContainsKey(site) &&
                Game.Experience == record[3] && Game.Coins == record[4] && Game.QuestProgress == 1 &&
                Game.ResidentCount == record[5],
                "the in-transit snapshot starts its archived construction clock at save time; opening it at +60s leaves one minute");
            At(record[2]+60100); yield return true;
            var restored = Game.ResidenceWorkers[site];
            var dispatched = ResidenceResidents.Single(r => r.Site == site);
            Require(Game.AvailableResidentCount == record[5]-1 && restored.DispatchedAt == record[2]+60100 &&
                Vector2.Distance(dispatched.Position, restored.Origin) < 1,
                "the 100ms callback restores a single builder at the front of the house");
            At(restored.ArrivesAt); yield return true;
            var labor = ResidenceResidents.Single(r => r.Site == site);
            Require(labor.Action == 7 && Vector2.Distance(labor.Position, restored.Target) < 1,
                "the restored builder starts hammering after the last step to the work point");
            if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
            CheckFrame(Capture("10-cold-worksite"),late);
            At(due-1); yield return true;
            Require(Game.GetLand(site) == LandStage.Building && Game.Experience == record[3],
                "the recovered house remains unfinished until its own saved deadline");
            At(due); yield return true;
            var born=CheckBirth();
            var disk = ReadIslandEstate();
            Require(disk.GetStructureId(site) == house && disk.GetLand(site) == LandStage.Ready &&
                disk.GetUpgradeLevel(site) == 0 && disk.OwnedCount(house) == 2 && disk.Experience == record[3]+15 &&
                disk.Coins == record[4] && disk.QuestProgress == 1 && disk.ResidentCount == record[5]+1 &&
                disk.HousedResidentCount == record[6]+1 && disk.AvailableResidentCount == record[5]+1,
                "the saved completion pays once and one household member appears; rereading the completed record changes nothing");
            Tap(ToScreen(site)); yield return true;
            Require(InBuildingInfo && InformationBuildingSite == site,"the new house opens its original residential info card after cold completion");
            MatchScreenArt(Capture("11-cold-residential-card"),"FieldClose",945,10,8);
            Console.WriteLine($"Cold load of in-transit snapshot at {record[2]} +60s: 60 seconds left; completed at {due}, in-area birth {born}. " +
                $"New first-grade red house {site}, XP {disk.Experience}, beans {disk.Coins}, population {disk.ResidentCount}, housed {disk.HousedResidentCount}, quest #4 {disk.QuestProgress}/1.");
            yield break;
        }

        int beans=Game.Coins, xp=Game.Experience, population=Game.ResidentCount, housed=Game.HousedResidentCount, shells=Game.BonusCurrency;
        Require(Game.QuestProgress==0 && Game.OwnedCount(house)==1 && Game.AvailableResidentCount==population &&
            Game.GetUpgradeLevel(scene.InitialObjects.Single(o=>o.Id==house).Site)==2, "distinguish the original grade-three red house from the new build");
        int[] empty=ReadFrame();
        Tap(new(946,711)); SelectStoreItem(house); yield return true;
        Capture("01-shop-red-house");
        Tap(new(266,683)); yield return true;
        Require(InManor && EditingObject && Game.SelectedConstructionId==house && Game.Coins==beans,
            $"the counter selects the red house before charging (manor={InManor}, editing={EditingObject}, id={Game.SelectedConstructionId}, " +
            $"beans={Game.Coins}, count={Game.HouseCount}, allowed={Game.CanSelectConstruction(house)}, order={item.FirstOrderQuest})");
        var occupied = scene.InitialObjects.Single(o => o.Id == house).Site;
        var centerTile = scene.Pick(scene.Center(occupied) - ToScreen(occupied) + new Vector2(Width / 2, Height / 2));
        Require(PreviewTile == new Tile(centerTile.X, centerTile.Y + 1),
            "the three-by-three house starts with its middle cell at the camera center");
        Tap(ToScreen(occupied));
        TapEditTool(0);
        yield return true;
        Require(EditingObject && PlacementError != null && Game.Coins == beans && Game.HouseCount == 1,
            "an occupied site explains the rejected checkmark and keeps the draft without a charge");
        Capture("blocked-site");
        if (PreviewTile is {} origin && origin != site) DragBuilding(origin,site);
        yield return true;
        var confirm=EditToolRect(0);
        MatchScreenArt(Capture("02-position-red-house"),"EditConfirm",confirm.X,confirm.Y,8);
        // A finger can move more than the map pan threshold while staying inside the checkmark.
        void ConfirmTouch(int dx, InputTouchState state)
        {
            var point = new InputPoint(Viewport.Transform.LogicalToPixels(confirm.X + 31 + dx, confirm.Y + 31));
            Input.Dispatch(InputEvent.Touch(new(17, point, default, true, state)));
        }
        ConfirmTouch(0, InputTouchState.Pressed);
        ConfirmTouch(70, InputTouchState.Released);
        Require(EditingObject && PreviewTile == site && Game.Coins == beans && PlacementError == null,
            "release outside the original button cancels without activating another tool");
        ConfirmTouch(0, InputTouchState.Pressed);
        ConfirmTouch(12, InputTouchState.Moved);
        ConfirmTouch(12, InputTouchState.Released);
        yield return true;
        Require(Game.GetStructureId(site)==house && Game.GetLand(site)==LandStage.Building &&
            Game.ResidenceWorkers.ContainsKey(site) && Game.QuestProgress==1 && Game.Coins==beans-30 &&
            Game.Experience==xp && Game.ResidentCount==population && Game.HousedResidentCount==housed,
            "confirming the location charges thirty beans and credits chapter 4 once, before a resident moves in");
        long paid = Game.ResidenceWorkers[site].OrderedAt;
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        MatchMapAmount(art,Capture("03-paid-house"),Foot()-new Vector2(18,69),"FieldGold","-30");
        At(paid+99); yield return true;
        Require(!ResidenceResidents.Any(r=>r.Site==site), "no resident is sent before the 100ms call");
        At(paid+100); yield return true;
        var job=Game.ResidenceWorkers[site];
        var start=ResidenceResidents.Single(r=>r.Key==job.Key);
        Require(job.ObjectId==house && job.Route.Count>0 && job.ArrivesAt>job.DispatchedAt &&
            Game.AvailableResidentCount==population-1 && Game.GetConstructionQuote(site,testTime) is {ProgressPercent:0,RemainingSeconds:120},
            "one real builder takes the job and the two-minute clock is still full");
        // Sample after the worker passes behind the starter spinach flag.
        long middle=job.DispatchedAt+(job.ArrivesAt-job.DispatchedAt)*7/10;
        At(middle); yield return true;
        var walking=ResidenceResidents.Single(r=>r.Key==job.Key);
        float walked=Vector2.Distance(walking.Position,start.Position);
        Require(walking.Action is 2 or 6 && walked>4,"the resident actually walks to the house");
        int[] approach=Capture("04-builder-on-route");
        MatchWaitingPreview(art,finished,Foot(),empty,approach);
        double age=(middle-paid-100)/1000d;
        float rise=(float)((1-Math.Abs(age/.8%2-1))*.2*finished.Source.Height);
        MatchDispatchClock(art,approach,Foot()-new Vector2(0,finished.Source.Height*.5f+rise),age,.8,1,"Residence");
        MatchCandyClock(art,approach,ScreenFoot(walking.Position)+new Vector2(20,-96),(middle-job.DispatchedAt)/1000d,true);
        byte[] archived=Storage.UserData.Read("manor/home.bin")!;
        long stamp=BinaryPrimitives.ReadInt64LittleEndian(archived.AsSpan(5));
        Require(stamp>=paid && stamp<job.ArrivesAt,"the archived save was actually written while the builder was still on the way");
        File.WriteAllBytes(stored,archived);
        Tap(ToScreen(site)); yield return true;
        Require(InConstructionInfo && Game.GetConstructionQuote(site,testTime) is {RemainingSeconds:120,ProgressPercent:0},
            "before arrival the same site opens its full-duration, zero-percent construction quote");
        At(job.ArrivesAt-1); yield return true;
        Require(Game.GetConstructionQuote(site,testTime) is {RemainingSeconds:120,ProgressPercent:0} &&
            Game.QuestProgress==1 && Game.Experience==xp && Game.ResidentCount==population,"waiting for the last travel millisecond pays nothing");
        At(job.ArrivesAt); yield return true;
        var active=Game.GetConstructionQuote(site,testTime);
        Require(InConstructionInfo && active is {DurationSeconds:120,RemainingSeconds:120} && active.Value.StartedAtMs==job.ArrivesAt &&
            Game.ResidenceWorkers[site].EndsAt==job.ArrivesAt+120000,
            "the open progress pane survives arrival, which starts the entire original 120-second construction timer");
        Tap(new(979,44)); yield return true;
        At(job.ArrivesAt+2750); yield return true;
        var builder=ResidenceResidents.Single(r=>r.Key==job.Key);
        Require(builder.Action==7 && Vector2.Distance(builder.Position,job.Target)<1,"the worker hammers at the original residential work point");
        int[] work=Capture("05-worker-hammering");
        MatchActorFrame(art,work,ScreenFoot(builder.Position),"Actor_mole_data","Actor_mole",[7]);
        // Advance rendered time as well as the controllable construction clock, so the purchase label has faded before completion.
        for (int i=0;i<32;i++)
        {
            testTime=testTime.AddMilliseconds(100);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
        }
        At(job.ArrivesAt+59999); yield return true;
        CheckFrame(Capture("06-before-half"),early);
        At(job.ArrivesAt+60000); yield return true;
        CheckFrame(Capture("07-at-half"),late);
        Tap(ToScreen(site)); yield return true;
        Require(InConstructionInfo && Game.GetConstructionQuote(site,testTime) is {RemainingSeconds:60,ProgressPercent:50},
            "click the original scaffold to see a one-minute remaining quote at the midpoint");
        MatchScreenArt(Capture("08-construction-pane"),"FieldClose",945,10,8);
        Tap(new(979,44)); yield return true;
        At(job.ArrivesAt+119999); yield return true;
        Require(Game.GetLand(site)==LandStage.Building && Game.AvailableResidentCount==population-1 &&
            Game.HousedResidentCount==housed && Game.Experience==xp,"construction retains one worker until the final millisecond");
        At(job.ArrivesAt+120000); yield return true;
        Require(Game.GetLand(site)==LandStage.Ready && Game.GetStructureId(site)==house && Game.GetUpgradeLevel(site)==0 &&
            Game.OwnedCount(house)==2 && Game.QuestProgress==1 && Game.ResidentCount==population+1 &&
            Game.HousedResidentCount==housed+1 && Game.AvailableResidentCount==population+1 &&
            !ResidenceResidents.Any(r=>r.Key==job.Key) && Game.Coins==beans-30 && Game.BonusCurrency==shells && Game.Experience==xp+15,
            "completion returns the builder, houses exactly one new resident, pays fifteen XP and does not charge or advance the quest again");
        int[] arrival=Capture("09-resident-moves-in");
        var bornSite=CheckBirth();
        MatchMapAmount(art,arrival,Foot()-new Vector2(18,45),"FieldXp","+15");
        MatchMapAmount(art,arrival,Foot()-new Vector2(18,5),"HudMole","+1");
        for (int i=0;i<32;i++)
        {
            testTime=testTime.AddMilliseconds(100);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
        }
        yield return true;
        CheckFrame(Capture("09a-finished-house"),finished);
        File.WriteAllLines(receipt,new long[]{site.X,site.Y,stamp,xp,Game.Coins,population,housed}.Select(v=>v.ToString()));
        Console.WriteLine($"Original 5001 at {site}: {beans}->{Game.Coins} beans, quest #4 0->1 on purchase. Worker called +{job.DispatchedAt-paid}ms, " +
            $"moved {walked:F1}px, arrived +{job.ArrivesAt-paid}ms, finished +120000ms. XP {xp}->{Game.Experience}, " +
            $"housed {housed}->{Game.HousedResidentCount}, workers {population}->{population-1}->{Game.AvailableResidentCount}, in-area birth {bornSite}.");
    }
}
