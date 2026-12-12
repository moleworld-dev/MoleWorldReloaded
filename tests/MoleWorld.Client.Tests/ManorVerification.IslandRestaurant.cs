using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2=System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandRestaurant(string session,Action travel)
    {
        IslandSave Read() => ReadAccountIsland();
        long Now()=>shopTestTime.ToUnixTimeSeconds();
        using var content=new ManorContent(Resources);
        var map=JsonSerializer.Deserialize(content.Data("GoldenIslandMap"),IslandJson.Default.IslandMap)!;
        bool reload=session=="island-restaurant-reload",maxGrade=session=="island-restaurant-max";
        if(!reload)
        {
            int gate=IslandStoryLevelXp(18);
            Require(Game.BeginFishing() && Game.CompleteFishing(1,gate-Game.Experience),"Unlock flight to the island");
            var seed=new GoldenIslandGame(map,null,Game.Experience,Now);
            seed.State.Popularity=160_000;seed.State.Coins=12_000;seed.State.Potatoes=30;
            seed.State.HasCollected=true;seed.State.Story=new(){LastQuestChapter=2};
            if(maxGrade)
            {
                seed.State.HouseLevel=5;seed.State.Popularity=6_560_000;seed.State.Coins=40_000;
                seed.State.HouseReady=Now()+43200;
            }
            InstallIslandFixture(seed.State);
        }
        travel();yield return true;
        var view=ActiveIslandView!;
        Vector2 Center(Rect b)=>new(b.X+b.Width/2,b.Y+b.Height/2);
        using var art=JsonDocument.Parse(content.Data("IslandRestaurantArt"));
        void CheckHouseFrame(int[] screen,int level)
        {
            var frame=art.RootElement.GetProperty("frames").GetProperty("house"+level);
            // Compare an unobstructed section of the original 301x243 house in the RestaurantView.
            var source=new Rect(frame[0].GetInt32()+47,frame[1].GetInt32()+71,160,111);
            MatchScreenArt(screen,"IslandRestaurantAtlas",854-150+47,281-121+71,9,source);
        }
        if(maxGrade)
        {
            Tap(view.HouseScreenPoint());yield return true;
            CheckHouseFrame(Capture("island-restaurant-level-five"),5);
            var before=Read();Tap(new(847,699));Tap(new(447,464));
            var job=Read();Require(job.HouseUpgradeReady==Now()+86400 && job.Coins==before.Coins-16000,
                "The final house upgrade consumes the grade six price and starts a new day-long job");
            shopTestTime=DateTimeOffset.FromUnixTimeSeconds(job.HouseUpgradeReady-1);
            Tap(new(776,699));shopTestTime=shopTestTime.AddSeconds(1);
            base.OnUpdate(TimeSpan.FromSeconds(2));Tap(new(447,464));yield return true;
            var max=Read();
            int medals=map.Economy.Achievements!.Where(m=>max.MedalDates.ContainsKey(m.Id) && !job.MedalDates.ContainsKey(m.Id)).Sum(m=>m.Shells);
            Require(max.HouseLevel==6 && max.HouseUpgradeReady==0 && max.Potatoes==job.Potatoes+medals,
                "Natural completion invalidates the open one-second shell quote");
            CheckHouseFrame(Capture("island-restaurant-max"),6);
            Key(KeyCode.Return);Tap(new(847,699));Tap(new(447,464));
            Require(Read().HouseLevel==6 && Read().Coins==max.Coins && Read().HouseUpgradeReady==0,
                "The maximum level has no further upgrade purchase");
            yield break;
        }
        if(!reload)
        {
            var start=Read();var flag=view.HouseFlagBounds();
            var flagScreen=Capture("island-restaurant-reward-flag");
            MatchScreenArt(flagScreen,"HudExperience",flag.X,flag.Y,10);
            Tap(Center(flag));var paid=Read();
            Require(PlayingFarmSound(99) && !PlayingFarmSound(30002),"A gift flag plays UI_020 alone");
            Require(!view.InRestaurant && paid.Coins==start.Coins+1080 && paid.Experience==start.Experience+2160 &&
                paid.HouseReady==Now()+43200,"XP flag collects once, stays on the map and starts twelve hours of cooldown");
            yield return true;
            foreach (var frame in CheckFloatingHouseIncome(flagScreen,paid.Coins-start.Coins,paid.Experience-start.Experience))
                yield return frame;
            Tap(Center(view.HouseFlagBounds()));yield return true;
            Require(view.InRestaurant && Read().Coins==paid.Coins,"Hammer flag opens the upgrade page without a payout");
            CheckHouseFrame(Capture("island-restaurant-eligible"),1);
            Tap(new(847,699));yield return true;
            MatchScreenArt(Capture("island-restaurant-quote"),"TravelConfirm",386,438,8);
            Tap(new(612,464));Require(Read().HouseUpgradeReady==0 && Read().Coins==paid.Coins,"Cancel keeps coins and house grade");
            Key(KeyCode.Return);Key(KeyCode.Return);
            var active=Read();
            Require(view.InRestaurant && active.HouseLevel==1 && active.HouseUpgradeReady==Now()+86400 &&
                active.Coins==paid.Coins-2000,"Confirmed upgrade costs 2000 coins and starts a 24-hour build");
            yield return true;Capture("island-restaurant-upgrading");
            Tap(new(776,699));yield return true;Capture("island-restaurant-speed-quote");
            Tap(new(612,464));Require(Read().Potatoes==30,"Cancellation preserves all shells");
            Tap(new(980,44));Require(!view.InRestaurant,"Close returns to the island");
            Key(KeyCode.Escape);Require(InManor,"Cold restart fixture returned from the island");
            yield break;
        }
        var restored=Read();
        Require(restored.HouseLevel==1 && restored.Coins==11080 && restored.HouseUpgradeReady>0,
            "Another Windows process restored the charged construction job");
        shopTestTime=DateTimeOffset.FromUnixTimeSeconds(restored.HouseUpgradeReady-3601);
        Tap(view.HouseScreenPoint());
        Require(PlayingFarmSound(30002),"House touch starts its original SOUND_069");
        yield return true;
        CheckHouseFrame(Capture("island-restaurant-reloaded"),1);
        Tap(new(776,699));Tap(new(447,464));
        var done=Read();
        int medalShells=map.Economy.Achievements!.Where(m=>done.MedalDates.ContainsKey(m.Id) && !restored.MedalDates.ContainsKey(m.Id)).Sum(m=>m.Shells);
        Require(done.Potatoes==restored.Potatoes-2+medalShells && done.HouseLevel==2 && done.HouseUpgradeReady==0,
            "A confirmed 3601-second quote costs two shells and completes grade two");
        yield return true;CheckHouseFrame(Capture("island-restaurant-level-two"),2);
        Key(KeyCode.Escape);
        shopTestTime=DateTimeOffset.FromUnixTimeSeconds(done.HouseReady);
        Tap(view.HouseScreenPoint());yield return true;
        var income=Read();
        Require(view.InRestaurant && income.Coins==done.Coins+2160 && income.Experience==done.Experience+4320 &&
            income.HouseReady==Now()+43200,"Tapping the body first collects grade two income and then opens the details");
        Tap(new(979,44));Tap(view.HouseScreenPoint());
        Require(view.InRestaurant && Read().Coins==income.Coins && Read().HouseReady==income.HouseReady,
            "The second body tap opens details without collecting twice");
        yield return true;Capture("island-restaurant-income");
    }
}
