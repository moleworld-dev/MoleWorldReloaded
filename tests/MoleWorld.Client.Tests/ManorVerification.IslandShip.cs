using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private void LocateWestDock()
    {
        OpenIslandLedgerFromStore();
        Tap(new(598,525));
    }

    private IEnumerable<bool> VerifyWestDock(string session,Action travel)
    {
        IslandSave Read() => ReadAccountIsland();
        void Write(GoldenIslandGame game) => InstallIslandFixture(game.State);
        long Now()=>CurrentTime.ToUnixTimeSeconds();
        using var content=new ManorContent(Resources);
        var map=JsonSerializer.Deserialize(content.Data("GoldenIslandMap"),IslandJson.Default.IslandMap)!;
        using var art=JsonDocument.Parse(content.Data("IslandShipArt"));
        void MatchFrame(int[] pixels,string frame,int x,int y)
        {
            var f=art.RootElement.GetProperty("frames").GetProperty(frame);
            var rect=new Rect(f[0].GetInt32(),f[1].GetInt32(),f[2].GetInt32(),f[3].GetInt32());
            MatchScreenArt(pixels,"IslandShipAtlas",x-rect.Width/2,y-rect.Height/2,9,rect);
        }
        const int lateDepartureXp = 400_000;
        bool reload=session=="island-ship-reload", late=session=="island-late";
        if (!reload)
        {
            int gate=late ? lateDepartureXp : IslandStoryLevelXp(18);
            Require(Game.BeginFishing() && Game.CompleteFishing(1,gate-Game.Experience),"Unlock the island flight");
            if (late) InstallVoyageFixture(Path.Combine(runRoot,"island-before-repair.json"), lateDepartureXp);
            else
            {
                var seed=new GoldenIslandGame(map,null,Game.Experience,Now);
                seed.State.Expansion=4; seed.State.HouseLevel=3; seed.State.Staff=5; seed.State.Coins=40000; seed.State.Potatoes=35;
                seed.State.Story=new(){LastQuestChapter=2,ReadLevelChapter=true};
                Write(seed);
            }
        }
        travel();yield return true;
        if(InIslandStory)FinishIslandStory(25);
        LocateWestDock();yield return true;
        var view=ActiveIslandView!;
        void TapFlag()
        {
            var flag=view.ShipFlagBounds();
            Tap(new(flag.X+flag.Width/2,flag.Y+flag.Height/2));
        }
        if(!reload)
        {
            var start=Read();
            Require(!start.ShipReady && start.RepairReady==0 && (!late || start.NextQuest==79),"Broken ship on the expanded west coast");
            Tap(view.ShipBodyPoint());yield return true;
            Require(view.InShipWindow && Read().RepairReady==0,"Tapping the wreck opens its details without starting repairs");
            MatchFrame(Capture("island-ship-wreck"),"button_fix_ship",685,679);
            Tap(new(685,679));yield return true;
            var fixing=Read();
            Require(fixing.RepairReady>=Now()+17998 && fixing.Staff==start.Staff && fixing.Coins==start.Coins,"Repair starts a five-hour clock without taking a resident or coins");
            MatchFrame(Capture("island-ship-repairing"),"progressbarback",812,370);
            Tap(new(685,679));yield return true;
            MatchScreenArt(Capture("island-ship-repair-quote"),"TravelConfirm",386,438,8);
            Tap(new(612,464));
            Require(Read().RepairReady==fixing.RepairReady && Read().Potatoes==start.Potatoes,"Rejecting the repair quote keeps its deadline");
            if(late)
            {
                Key(KeyCode.Escape);Key(KeyCode.Escape);Require(InManor,"Leave after scheduling the repair");
                InstallVoyageFixture(Path.Combine(runRoot,"island-earned.json"), lateDepartureXp);
                travel();yield return true;view=ActiveIslandView!;
                LocateWestDock();yield return true;Capture("golden-island-developed");
            }
            else
            {
                Tap(new(685,679));Tap(new(447,464));yield return true;
                Require(Read().ShipReady && Read().RepairReady==0 && Read().Potatoes==start.Potatoes-5,"Five shells finish only the current repair");
            }
            TapFlag();yield return true;
            MatchFrame(Capture("island-ship-routes"),"discover_buttonExplore",732,713);
            Tap(new(808,574));yield return true;
            MatchScreenArt(Capture("island-ship-chart-locked"),"TravelConfirm",459,438,8);
            Tap(new(520,464));Tap(new(808,635));Tap(new(520,464));
            Tap(new(732,713));Tap(new(520,464));
            var dock=Read();Require(dock.SailReady==0,"Locked charts and missing route/crew never dispatch the ship");
            Tap(new(808,452));
            for(int i=0;i<4;i++)Tap(new(990,363));
            if (!late)
            {
                yield return true;Capture("island-ship-full-crew");
                Tap(new(732,713));yield return true;
                MatchScreenArt(Capture("island-ship-sailing-quote"),"TravelConfirm",386,438,8);
                Tap(new(612,464));
                Require(Read().SailReady==0 && Read().Potatoes==dock.Potatoes,"Cancelling the four-worker quote preserves shells");
                for(int i=0;i<3;i++)Tap(new(640,363));
            }
            else {Key(KeyCode.Escape);TapFlag();Tap(new(808,452));Tap(new(990,363));}
            Tap(new(732,713));yield return true;
            var sailed=Read();
            Require(!view.InShipWindow && sailed.SailingMap==801 && sailed.SailingCrew==1 && sailed.Coins==dock.Coins-2250 &&
                sailed.SailReady-sailed.SailStart==(Game.Level >= 30 ? 9000 : 10800),"Single-worker voyage consumes its original fare and leaves the dock on the current membership timer");
            if(!late)shopTestTime=shopTestTime.AddSeconds(10);
            Tap(view.ShipBodyPoint());yield return true;
            Require(!view.InShipWindow,"An underway ship does not reopen the dock panel");
            Capture("island-ship-departed");Key(KeyCode.Escape);Require(InManor,"Return to the estate during a voyage");
            if(late)
            {
                InstallVoyageFixture(Path.Combine(runRoot,"island-returning.json"), lateDepartureXp);
                travel();yield return true;view=ActiveIslandView!;LocateWestDock();yield return true;TapFlag();yield return true;
                Require(view.InShipRewards && Read().SailingCrew==0 && Read().Cargo.Count>0,"Earned island profile returns workers before cargo collection");
                Capture("golden-island-cargo");Tap(new(778,236));OpenIslandLedgerFromStore();Tap(new(796,523));Tap(view.CafeHousePoint());Tap(new(851,269));yield return true;
                Require(Read().CafeJobs.Any(c=>c.Id==1),"Cafe contracts remain available independently of the ship");
                Capture("golden-island-cafe");
                Console.WriteLine("D3D11 West Dock: historical quest 79, completed island, old voyage return and cafe entry passed.");
                yield break;
            }
            // Two already-drawn members of the four-worker 801 pool isolate the two payout branches.
            var returning=ReadIslandModel(map,Now);
            returning.State.SailingCrew=4;returning.State.Cargo=[33006,701];
            returning.State.SailStart=Now()-10801;returning.State.SailReady=Now()-1;
            Write(returning);
            travel();yield return true;view=ActiveIslandView!;LocateWestDock();yield return true;TapFlag();yield return true;
            Require(view.InShipRewards && Read().SailingCrew==0,"Return flag opens the individual gifts and releases the crew");
            var rewards=Capture("island-ship-returned");MatchFrame(rewards,"discover_getItem",512,248);
            var before=Read();Tap(new(453,345));yield return true;
            Require(Read().Coins==before.Coins+1000 && Read().Cargo.SequenceEqual([33006]),"Only the selected coin reward is paid");
            Tap(new(453,345));Require(Read().Coins==before.Coins+1000,"Repeated tap on the empty card cannot pay again");
            Tap(new(333,357));yield return true;
            Require(!view.InShipWindow && Read().Cargo.SequenceEqual([33006]),"Physical reward remains on board until placement");
            Tap(new(945,718));Key(KeyCode.Escape);Require(InManor,"Cancel free placement and return home");
            File.WriteAllText(Path.Combine(runRoot,"west-dock-coins"),Read().Coins.ToString());
            Console.WriteLine("D3D11 West Dock: original ship controls, routes, return, individual payout and cancelled placement passed.");
            yield break;
        }
        Require(Read().Cargo.SequenceEqual([33006]) && Read().Coins.ToString()==File.ReadAllText(Path.Combine(runRoot,"west-dock-coins")),
            "Separate Windows process keeps the claimed coin and cancelled physical reward distinct");
        TapFlag();yield return true;Capture("island-ship-cargo-reload");
        Tap(new(333,357));yield return true;
        var snapshot=Read();
        var model=ReadIslandModel(map,Now);
        var decor=model.Decor(33006);var site=model.NearestWaterSite(decor)!.Value;
        var b=model.Ship;
        Vector2 offset=new Vector2(b.X+b.W*.5f,b.Y+b.H*.62f)-view.ShipBodyPoint();
        Tap(site.Center-offset);yield return true;
        var placed=Read();Require(placed.Cargo.Count==0 && placed.Coins==snapshot.Coins && placed.Potatoes==snapshot.Potatoes &&
            placed.Decor.Count(d=>d.Id==33006)==snapshot.Decor.Count(d=>d.Id==33006)+1,"A free sea object is committed once on valid water");
        LocateWestDock();yield return true;Tap(view.ShipBodyPoint());yield return true;
        MatchScreenArt(Capture("island-ship-maintenance"),"TravelConfirm",386,438,8);
        Tap(new(612,464));Require(Read().NextSail==placed.NextSail,"Declining maintenance leaves the clock");
        Tap(view.ShipBodyPoint());Tap(new(447,464));yield return true;
        Require(view.InShipWindow && Read().NextSail==0 && Read().Potatoes==placed.Potatoes-10,"Ten shells reopen the repaired dock once");
        Capture("island-ship-next-departure");
        var ready=Read();
        Tap(new(808,452));
        for(int i=0;i<4;i++)Tap(new(990,363));
        Tap(new(732,713));Tap(new(447,464));yield return true;
        var next=Read();
        Require(!view.InShipWindow && next.SailingCrew==4 && next.Potatoes==ready.Potatoes-8 && next.Coins==ready.Coins,
            "A confirmed four-worker departure charges exactly eight shells and no island coins");
        Console.WriteLine("D3D11 West Dock: partial cargo survived restart, committed once, paid maintenance and a four-worker voyage.");
    }
}
