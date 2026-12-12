using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Mining;
using MoleWorld.Client.Plow;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Resources;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool WorkshopPlaySession { get; init; }

    private T WorkshopBoard<T>() where T : ArcadeBoard =>
        (T)(typeof(ManorApp).GetField("board",System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(this)
        ?? throw new InvalidOperationException("The original game room did not launch its board."));

    private IEnumerable<bool> VerifyWorkshopPlay()
    {
        using var content = new ManorContent(Resources);
        var map = ManorScene.Load(content.Data("Manor_home")).Map;
        Tile mine = new(94,9), workshop = new(84,12);
        var farm = FarmGame.CreateEstate(map,CurrentTime,[new(mine,6004,0,4,0),new(workshop,13001,0,4,0)]);
        Require(farm.BeginFishing() && farm.CompleteFishing(0,400_000),"unlock the mine and engineering room stages");
        Storage!.UserData.Write("manor/home.bin",farm.Save());
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        void Tick(double dt) => base.OnUpdate(TimeSpan.FromSeconds(dt));
        void EnterRoom(Tile site)
        {
            Tap(ToScreen(site));
            Tap(new(854,657));
            Key(KeyCode.Return);
            Tick(.016);
        }

        EnterRoom(workshop);
        var plow = WorkshopBoard<PlowGame>();
        Require(Game.PlowPending,"engineering room starts stage 1");
        yield return true;
        var screen = Capture("workshop-stakes-opening");
        VerifyWorkshopSprite(screen,"Plow","timeleft1",64,459);
        VerifyWorkshopSprite(screen,"Plow","clock_3",130,284);
        VerifyWorkshopSprite(screen,"Plow","clock_0",130,344);
        VerifyWorkshopSprite(screen,"Plow","clock_5",93,489);
        VerifyWorkshopSprite(screen,"Plow","clock_0",117,489);
        VerifyWorkshopSprite(screen,"Plow","molehit6",297,445);
        List<int> sounds=[];
        plow.Sound += sounds.Add;
        Tap(new(500,515));
        Require(plow.HitCount == 0 && sounds.Contains(91),"wrong starting stake plays original rejection sound");
        Tap(new(348,515)); Tick(.55); Tap(new(424,515));
        Require(plow.HitCount == 1,"sideways 7-frame animation runs twice before the next input");
        Tick(.045); Tap(new(424,515));
        Require(plow.HitCount == 2 && sounds.Contains(89),"adjacent forward stake after the hammer completes");
        Tick(.25); yield return true; Capture("workshop-stakes-hammer");
        Tick(.36); Tap(new(348,515));
        for (int i=2;i<6;i++) { Tap(new(348+76*i,515)); Tick(.60); }
        Require(plow.HitCount == 6,"reverse movement and repeated stakes cannot increase the score");
        int xp=Game.Experience, beans=Game.Coins;
        for (int i=0;!plow.IsResult && i<51;i++) Tick(1);
        Require(plow.CompletedRound && plow.RewardXp==60 && plow.RewardCoins==0,"original six-stake work and three unused rock breaks yield 60 XP");
        Require(sounds.Count(id=>id==101)==2,"two earned stars produce two landing sounds");
        yield return true; Capture("workshop-stakes-result");
        Key(KeyCode.Return); Tick(.016);
        Require(!Game.PlowPending && Game.Experience==xp+60 && Game.Coins==beans && Game.TotalPlow==6,"engineering room pays exactly once");
        Require(!Game.CompletePlow(6,60,0,1),"stake rewards cannot be claimed twice");
        DismissWorkshopNotices();

        EnterRoom(mine);
        var mining = WorkshopBoard<MiningGame>();
        Require(Game.MiningPending,"mine starts stage 1");
        yield return true;
        screen=Capture("workshop-mining-opening");
        VerifyWorkshopSprite(screen,"Mining","timeleft1",830,20);
        VerifyWorkshopSprite(screen,"Mining","clock_5",946,20);
        VerifyWorkshopSprite(screen,"Mining","clock_9",970,20);
        Vector2 ore = LocateOre(screen);
        Tap(ore); Tick(.29); Tap(ore); Tick(.025);
        for(int i=1;i<13;i++) { Tap(ore); Tick(.315); }
        Require(mining.HitCount==0,"0.29-second second strike was rejected and thirteen ordinary blows leave ore intact");
        Tap(ore); Tick(.085);
        Require(mining.HitCount>0,"fourteenth ordinary blow breaks a rock");
        yield return true; Capture("workshop-mining-impact");
        Tick(.38); yield return true; Capture("workshop-mining-flight");
        foreach (int y in new[]{365,465,550})
            foreach(int x in new[]{210,345,475,590})
                for(int i=0;i<14 && !mining.IsResult;i++) { Tap(new(x,y)); Tick(.315); }
        xp=Game.Experience; beans=Game.Coins;
        for(int i=0;i<61 && !mining.IsResult;i++) Tick(1);
        int earnedXp=0,earnedCoins=0;
        for(int k=0;k<mining.MinedCounts.Count;k++)
        {
            var reward=MiningGame.MineralReward(k);
            earnedXp+=mining.MinedCounts[k]*reward.Xp;
            earnedCoins+=mining.MinedCounts[k]*reward.Coins;
        }
        Require(mining.CompletedRound && mining.MinedCounts.Sum()==mining.HitCount && earnedXp+earnedCoins>0 &&
            earnedXp==mining.RewardXp && earnedCoins==mining.RewardCoins,"nine mineral counts account for both currencies");
        yield return true; Capture("workshop-mining-result");
        Key(KeyCode.Return); Tick(.016);
        Require(!Game.MiningPending && Game.Experience==xp+earnedXp && Game.Coins==beans+earnedCoins && Game.TotalMining==mining.HitCount,
            "mine pays each counted mineral once at the built house");
        Require(!Game.CompleteMining(1,earnedXp,earnedCoins,1),"mine rewards cannot be claimed twice");
        DismissWorkshopNotices();
        Tap(ToScreen(workshop)); Tap(new(790,681)); Key(KeyCode.Return); Tick(.016);
        var practice=WorkshopBoard<PlowGame>();
        Require(practice.Practice && practice.HasPlayed,"a used engineering room offers practice");
        Tap(new(348,515)); Tick(.6); Tap(new(424,515)); Tick(.6);
        Require(practice.HitCount==2,"practice has the normal hammer mechanics");
        Tap(new(37,37));
        double paused=practice.SecondsLeft;
        Tick(.75);
        Require(practice.IsPaused && practice.SecondsLeft==paused,"time and input stop on the native pause page");
        Tap(new(592,459)); Tick(.016);
        Require(practice.IsClosed && practice.RewardXp==0 && practice.HitCount==0 && Game.TotalPlow==6 && !Game.PlowPending,
            "quitting a partially played practice game clears its work without a second payout");
        Console.WriteLine($"D3D11 workshop: six stakes/60 XP, both native HUDs, 14-hit ore, swing lock, nine mineral counts and single settlement. Mining={mining.HitCount},XP={earnedXp},coins={earnedCoins}.");
    }

    private Vector2 LocateOre(int[] pixels)
    {
        const int facet=0xbbbb99;
        for (int y=340;y<560;y+=2)
        for (int x=175;x<635;x+=2)
        {
            int i=y*Width+x;
            if ((pixels[i]&0xffffff)==facet && (pixels[i+3]&0xffffff)==facet && (pixels[i+3*Width]&0xffffff)==facet) return new(x,y);
        }
        throw new InvalidOperationException("No opaque grey ore facet found on the original rock wall.");
    }

    private void DismissWorkshopNotices()
    {
        if (InCampaign) Key(KeyCode.Escape);
        while (DisplayedManorLevel.HasValue) Key(KeyCode.Return);
    }

    private void VerifyWorkshopSprite(int[] screen, string game, string frame, int left, int top)
    {
        using var resource = Resources.Get<BinaryResource>(new("mole",game+"_data")).Load();
        using var json = JsonDocument.Parse(resource.Value.Bytes);
        var rect = json.RootElement.GetProperty(frame);
        if (rect[2].GetInt32()%2==1 && rect[3].GetInt32()%2==1)
        {
            // Centring an odd-sized image on an integer pixel puts each edge on a half pixel.
            using var atlas=Resources.Get<Image>(new("mole",game+"_sheet")).Load();
            int stride=atlas.Value.Width;
            var texels=new int[stride*atlas.Value.Height];
            Render.GraphicsDriver.GetImageData(atlas.Value,texels);
            int total=0,matches=0;
            for(int y=1;y<rect[3].GetInt32()-2;y+=2)
            for(int x=1;x<rect[2].GetInt32()-2;x+=2)
            {
                int i=(rect[1].GetInt32()+y)*stride+rect[0].GetInt32()+x;
                int a=texels[i], b=texels[i+1], c=texels[i+stride], d=texels[i+stride+1];
                if ((uint)(a&b&c&d)>>24 !=255) continue;
                int actual=screen[(y+top)*Width+x+left];
                bool ok=true;
                for (int shift=0;shift<24;shift+=8)
                {
                    int channel=(((a>>shift)&255)+((b>>shift)&255)+((c>>shift)&255)+((d>>shift)&255)+2)/4;
                    ok &= Math.Abs(channel-((actual>>shift)&255))<=9;
                }
                total++;
                if (ok) matches++;
            }
            Require(total>30 && matches>=total*.8,$"{game}.{frame} expected at {left},{top}: {matches}/{total} interpolated texels");
            return;
        }
        MatchScreenArt(screen,game+"_sheet",left,top,9,
            new Rect(rect[0].GetInt32(),rect[1].GetInt32(),rect[2].GetInt32(),rect[3].GetInt32()));
    }
}
