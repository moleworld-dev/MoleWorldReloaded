using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2=System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandCafe(string session,Action travel)
    {
        long Now()=>CurrentTime.ToUnixTimeSeconds();
        IslandSave Read() => ReadAccountIsland();
        void LocateCafe(){ OpenIslandLedgerFromStore(); Tap(new(796,523)); }
        bool reload=session=="island-cafe-reload", legacy=session=="island-cafe-legacy";
        using var content=new ManorContent(Resources);
        var map=JsonSerializer.Deserialize(content.Data("GoldenIslandMap"),IslandJson.Default.IslandMap)!;
        if(!reload)
        {
            int xp=IslandStoryLevelXp(32);
            Require(Game.BeginFishing() && Game.CompleteFishing(1,xp-Game.Experience),"Island flight and land level");
            if(legacy)
            {
                // Byte-for-byte save emitted by the previous 872 Windows model.
                using var original=typeof(ManorVerification).Assembly.GetManifestResourceStream("Tests.Island872Cafe.json")!;
                using var bytes=new MemoryStream();original.CopyTo(bytes);
                var saved=JsonSerializer.Deserialize(bytes.ToArray(),IslandJson.Default.IslandSave)!;
                shopTestTime=DateTimeOffset.FromUnixTimeSeconds(saved.CafeJobs.Single().Due+1);
                InstallIslandFixture(saved);
            }
            else
            {
                var seed=new GoldenIslandGame(map,null,Game.Experience,Now);
                seed.State.Expansion=2;seed.State.Coins=95_000;seed.State.Staff=5;seed.State.HouseLevel=3;
                seed.State.HasCollected=true;seed.State.Story=new(){LastQuestChapter=2,ReadLevelChapter=true};
                InstallIslandFixture(seed.State);
            }
        }
        travel();yield return true;
        var view=ActiveIslandView!;
        void OpenFromFlag()
        {
            var r=view.CafeFlagBounds();Tap(new(r.X+r.Width/2,r.Y+r.Height/2));
        }
        using var art=JsonDocument.Parse(content.Data("IslandCafeArt"));
        void MatchFrame(int[] shot,string name,int x,int y)
        {
            var f=art.RootElement.GetProperty("frames").GetProperty(name);
            MatchScreenArt(shot,"IslandCafeAtlas",x,y,9,new(f[0].GetInt32(),f[1].GetInt32(),f[2].GetInt32(),f[3].GetInt32()));
        }
        if(legacy)
        {
            LocateCafe();yield return true;
            Require(view.InCafe && Read().Expansion==0,"Carry-forward entrance allows pre-expansion legacy jobs");
            var old=Capture("island-cafe-old-unclaimed");MatchFrame(old,"cafe_getReward",754,241);
            long before=Read().Experience;Tap(new(827,269));Tap(new(320,345));
            Require(!view.InCafe && Read().Experience==before+640 && Read().CafeCompleted.Contains(8) && Read().CafeJobs.Count==0,"Old job can be fully collected before rebuilding access");
            LocateCafe();Tap(new(520,464));
            Require(!view.InCafe && Read().CafeJobs.Count==0,"Pre-expansion shortcut offers no new jobs");
            Console.WriteLine("D3D11 Cafe: existing early contract can close before third expansion.");
            yield break;
        }
        if(!reload)
        {
            LocateCafe();yield return true;
            Require(!Read().CafeBookSeen && Read().CafeJobs.Count==0,"The early shore cannot open new commissions");
            Tap(new(520,464));OpenIslandLedgerFromStore();Tap(new(202,525));
            Require(view.SelectedStoreId==31003,"Third coastal expansion selected in the original shop");
            Tap(new(266,683));yield return true;
            Require(Read().Expansion==3 && !view.InIslandStore,"Buying the third expansion reaches the cafe");
            // Walk the camera directly to the original (line 20,column -9) shore, without the ledger shortcut.
            for(int i=0;i<32 && view.CafeHousePoint().X<280;i++)Key(KeyCode.Left);
            for(int i=0;i<20 && view.CafeHousePoint().Y>620;i++)Key(KeyCode.Down);
            yield return true;
            var center=view.CafeHousePoint();
            var house=Capture("island-cafe-building");
            MatchScreenArt(house,"IslandCafeHouse",(int)center.X-65,(int)center.Y-60,9,new(35,70,110,100));
            Tap(center);yield return true;
            Require(view.InCafe && PlayingFarmSound(32031) && Read().CafeBookSeen,"Real cafe opens the full-screen wish list with SOUND_093");
            var first=Capture("island-cafe-wishes");
            MatchFrame(first,"cafe_shopTitle",406,25);MatchFrame(first,"cafe_takeQuest",792,241);
            MatchFrame(first,"cafe_questNew",97,163);
            Tap(new(850,269));Tap(new(850,419));Tap(new(850,569));yield return true;
            var accepted=Read();
            Require(accepted.CafeJobs.Select(j=>j.Id).SequenceEqual([1,2,3]) && accepted.CafeJobs[1].Due==Now()+28800,
                "Three original commission buttons, eight-hour island work");
            var busy=Capture("island-cafe-working");MatchFrame(busy,"cafe_recieveQuest",792,391);
            // Bring commission 4 into view through the same directional controls as the player.
            for(int i=0;i<3;i++)Key(KeyCode.Down);
            Key(KeyCode.Return);yield return true;MatchScreenArt(Capture("island-cafe-capacity"),"TravelConfirm",459,438,8);
            Tap(new(520,464));Key(KeyCode.Escape);OpenFromFlag();yield return true;
            shopTestTime=shopTestTime.AddHours(8);base.OnUpdate(TimeSpan.FromSeconds(2));yield return true;
            var done=Capture("island-cafe-completed");MatchFrame(done,"cafe_getReward",754,391);
            Tap(new(827,419));yield return true;
            Require(view.InCafeRewards,"Completed order opens original NewRewardsLayer");
            var before=Read();Capture("island-cafe-gifts");
            Tap(new(320,345));Tap(new(320,345));
            var partial=Read();
            Require(partial.Experience==before.Experience+4000 && partial.Coins==before.Coins &&
                partial.CafeJobs.Single(j=>j.Id==2).RemainingGifts!.SequenceEqual([701]),"XP card pays once and leaves the gold card untouched");
            Tap(new(778,236));Key(KeyCode.Escape);Require(InManor,"Exit before the final cafe payout");
            File.WriteAllText(Path.Combine(runRoot,"island-cafe-xp"),partial.Experience.ToString());
            Console.WriteLine("D3D11 Cafe: west expansion, building, native list, three-job cap, timed completion and partial cards passed.");
            yield break;
        }
        LocateCafe();OpenFromFlag();yield return true;
        var restored=Read();
        Require(restored.Expansion==3 && restored.CafeBookSeen && restored.Experience.ToString()==File.ReadAllText(Path.Combine(runRoot,"island-cafe-xp")) &&
            restored.CafeJobs.Single(j=>j.Id==2).RemainingGifts!.SequenceEqual([701]),"Independent process retains only the unclaimed card");
        Tap(new(827,419));yield return true;Capture("island-cafe-reload");
        Tap(new(320,345));yield return true;
        Require(!view.InCafe && Read().Coins==restored.Coins+2000 && Read().Experience==restored.Experience && Read().CafeCompleted.Contains(2),
            "Last currency card ends the commission and frees its slot");
        OpenFromFlag();for(int i=0;i<14;i++)Key(KeyCode.Down);
        Key(KeyCode.Return);yield return true;
        var fragmentJob=Read().CafeJobs.Single(j=>j.Id==16);
        Require(fragmentJob.Due==Now()+18000,"Reach the sixteenth wish through the original scrolling list");
        shopTestTime=shopTestTime.AddHours(5);base.OnUpdate(TimeSpan.FromSeconds(2));Key(KeyCode.Return);yield return true;
        Require(view.InCafeRewards,"Late contract exposes a fragment and XP separately");
        Capture("island-cafe-map-fragment");Tap(new(333,357));yield return true;
        var fragment=Read();
        Require(!view.InCafe && fragment.Fragments.Contains(31010) && fragment.CafeJobs.Single(j=>j.Id==16).RemainingGifts!.SequenceEqual([702]) &&
            fragment.Coins==restored.Coins+2000,"Original fragment branch adds to chart book without purchasing or placing map decor");
        Console.WriteLine("D3D11 Cafe: restart, remaining gold, sixteenth wish, fragment chart and separate XP passed.");
    }
}
