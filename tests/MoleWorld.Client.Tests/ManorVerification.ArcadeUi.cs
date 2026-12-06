using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using System.Text.Json;

internal sealed partial class ManorVerification
{
    internal int ArcadeUiSession { get; init; }

    private IEnumerable<bool> VerifyArcadeUi()
    {
        int id = ArcadeUiSession;
        var site = new Tile(94,9);
        using var content = new ManorContent(Resources);
        var map = ManorScene.Load(content.Data("Manor_home")).Map;
        int room = ManorCatalog.Default.Items.First(i => i.Field("game_id")==id).Id;
        var estate = FarmGame.CreateEstate(map,CurrentTime,[new(site,room,0,4,0)]);
        Require(estate.BeginFishing() && estate.CompleteFishing(0,400_000),"Unlock the four iPad galleries");
        Storage!.UserData.Write("manor/home.bin",estate.Save());
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Tap(ToScreen(site)); Tap(new(854,657));
        yield return true;
        var board = id==1 ? null : WorkshopBoard<ArcadeBoard>();
        var fruit = id==1 ? ActiveFruitRound : null;
        Require(fruit!=null || board!=null,"Open the selector from its built house");
        using var frames = JsonDocument.Parse(content.Data("TimedArcadeFrames"));
        var rects = frames.RootElement.GetProperty("frames");
        void Art(int[] actual,string key,int left,int top)
        {
            var a=rects.GetProperty(key);
            MatchScreenArt(actual,"TimedArcadeAtlas",left,top,9,new Rect(a[0].GetInt32(),a[1].GetInt32(),a[2].GetInt32(),a[3].GetInt32()));
        }
        var screen=Capture($"arcade-{id}-choose");
        Art(screen,"game_name_"+id,409,18);
        Art(screen,new[]{"","gameprompt_3","gameprompt_2","gameprompt","gamespiling"}[id],298,163);
        var scale = Render.ScreenScales;
        void Finger(int x,int y,InputTouchState state) => Input.Dispatch(InputEvent.Touch(new(19,
            new(scale.TransX+x*scale.ScaleRatioX,scale.TransY+y*scale.ScaleRatioY),default,true,state)));
        void Touch(int x,int y)
        {
            Finger(x,y,InputTouchState.Pressed);
            Finger(x,y,InputTouchState.Released);
        }
        if (id==1)
        {
            Finger(850,535,InputTouchState.Pressed); Finger(360,535,InputTouchState.Moved); Finger(360,535,InputTouchState.Released);
            Require(!fruit!.HasPlayed,"Swiping the gallery does not start a round");
            yield return true;
            Capture("arcade-1-last-stage");
            Touch(824,535);
            Require(fruit.StageNumber==5 && fruit.HasPlayed,"Touch the fifth card exposed by scrolling");
        }
        else if (id==2)
        {
            Key(KeyCode.Right); Key(KeyCode.Return);
            Require(board!.StageNumber==2 && board.HasPlayed,"Choose the second stage with arrows and Enter");
        }
        else Touch(200,535);
        yield return true;
        Touch(37,37);
        double remaining=fruit?.SecondsLeft ?? board!.SecondsLeft;
        base.OnUpdate(TimeSpan.FromSeconds(.75));
        Require((fruit?.IsPaused ?? board!.IsPaused) && remaining==(fruit?.SecondsLeft ?? board!.SecondsLeft),"The upper-left pause freezes the timer");
        yield return true;
        screen=Capture($"arcade-{id}-pause");
        Art(screen,"buttoncontinue1",360,433);
        Art(screen,"buttonexit1",520,433);
        if (id==2) Key(KeyCode.Return); else Touch(432,459);
        Require(!(fruit?.IsPaused ?? board!.IsPaused),"Resume through the matching input");
        void Tick(double dt) => base.OnUpdate(TimeSpan.FromSeconds(dt));
        int initialXp=Game.Experience,initialCoins=Game.Coins;
        if (id==1)
        {
            for(int i=0;i<1200 && fruit!.HitCount<40 && !fruit.IsResult;i++)
            {
                Tick(.04);
                foreach(var target in fruit.Targets.Where(t=>t.Kind!=8 && t.At.Y is > 110 and < 650).ToArray())
                {
                    Finger((int)target.At.X-50,(int)target.At.Y-3,InputTouchState.Pressed); Finger((int)target.At.X,(int)target.At.Y,InputTouchState.Moved);
                    Finger((int)target.At.X+45,(int)target.At.Y+4,InputTouchState.Released);
                }
            }
        }
        if(id==2)
        {
            for(int t=0;t<40 && !board!.IsResult;t++)
            {
                for(int y=130;y<710 && !board.IsResult;y+=46)
                    for(int x=20;x<1000 && !board.IsResult;x+=48) Tap(new(x,y));
                Tick(1);
            }
        }
        if(id==3)
        {
            foreach(int y in new[]{365,465,550})
                foreach(int x in new[]{210,345,475,590})
                    for(int n=0;n<14 && !board!.IsResult;n++) { Tap(new(x,y)); Tick(.315); }
        }
        if(id==4)
        {
            for(int i=0;i<6;i++) { Tap(new(348+76*i,515)); Tick(.60); }
        }
        for (int t=0;t<100 && !(fruit?.IsResult ?? board!.IsResult);t++) Tick(1);
        Require(fruit?.CompletedRound ?? board!.CompletedRound,"A naturally expired timer dispatches the achievement layer");
        int earnedXp=fruit?.RewardXp ?? board!.RewardXp, earnedCoins=fruit?.RewardCoins ?? board!.RewardCoins;
        Require(earnedXp+earnedCoins>0 && Game.Experience==initialXp && Game.Coins==initialCoins,"An earned reward remains pending until the result window closes");
        yield return true;
        screen=Capture($"arcade-{id}-result");
        Art(screen,"buttonconfirm1",892,706);
        if(id==3) Art(screen,"anzhuo",20,519);
        else Art(screen,"game_name_"+id,409,18);
        if(id==4) Key(KeyCode.Escape); else if(id==2) Key(KeyCode.Return); else Touch(953,732);
        // Result callbacks commit during OnUpdate. Two draws can occur without a fixed update.
        Tick(.02);
        yield return true;
        Require(InManor && (fruit?.ConfirmedReward ?? board!.ConfirmedReward)==(id!=4),"Right-hand OK and top close have separate achievement signals");
        Require(Game.Experience==initialXp+earnedXp && Game.Coins==initialCoins+earnedCoins,"Close and confirm both settle actual earned currency once");
        Require(Game.ArcadeCooldownRemaining(site,CurrentTime)>0,"The building now offers practice");
        // A second visit during the same building's cooldown only offers practice without spending shells.
        Tap(ToScreen(site)); Tap(new(795,665));
        Key(KeyCode.Return);
        yield return true;
        fruit=id==1?ActiveFruitRound:null;
        board=id==1?null:WorkshopBoard<ArcadeBoard>();
        Require(fruit?.Practice ?? board!.Practice,"The cooldown room launched a genuine practice");
        if (id==1)
        {
            for(int t=0;t<65&&!fruit!.IsResult;t++) Tick(1);
            yield return true;
            screen=Capture("arcade-1-practice-result");
            Touch(953,732);
            Require(fruit!.IsResult && !fruit.IsClosed,"Practice has no reward-confirm button");
            Touch(980,40);
        }
        else { Touch(37,37); Touch(592,459); }
        Tick(.02);
        yield return true;
        Require(InManor && Game.Experience==initialXp+earnedXp && Game.Coins==initialCoins+earnedCoins,"Practice exits cleanly with no second payout");
        Console.WriteLine($"game={id} completed; earned XP={earnedXp}, coins={earnedCoins}; practice checked");
    }
}
