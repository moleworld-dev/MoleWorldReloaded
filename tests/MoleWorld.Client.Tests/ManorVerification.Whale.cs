using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyWhaleArt()
    {
        const int id = FarmGame.WhiteWhaleId;
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var estate = FarmGame.CreateEstate(scene.Map,CurrentTime,[]);
        // This isolated visual fixture starts immediately after the event has awarded its gift.
        ((IDictionary<int,int>)estate.GiftInventory).Add(id,1);
        Storage!.UserData.Write("manor/home.bin",estate.Save());
        Tap(new(512,686));
        if (InCampaign) Key(KeyCode.Escape);
        Require(InManor && Game.InventoryCount(id)==1,"restore the awarded beluga");

        Key((KeyCode)'V'); Tap(new(201,515)); Tap(new(341,148));
        yield return true;
        var first = Capture("molele-normal");
        testTime = testTime.AddSeconds(.23);
        yield return true;
        Require(Changed(first,ReadFrame(),new(294,212,165,235))>80,"ordinary Molele (96) appears and moves");
        Key(KeyCode.Escape); Key(KeyCode.Escape); Key(KeyCode.Escape);
        Require(InManor,"return from ordinary Molele");

        Key((KeyCode)'B');
        Tap(new(720, 376));
        Tap(new(405, 146));
        int giftIndex = Array.FindIndex(ManorStore.Merchandise(Game, 19), entry => entry.Id == id);
        Require(giftIndex >= 0, "event reward appears in warehouse");
        int index = Game.GetStoredStacks().Length + giftIndex;
        for (int i = 0; i < index / 4; i++) Key(KeyCode.Next);
        for (int i = 0; i < index % 4; i++) Key(KeyCode.Right);
        Tap(new(266, 683));
        Require(InManor && Game.SelectedConstructionId==id,"warehouse selected beluga placement");
        var saved = Game.Save();
        var options = from x in Enumerable.Range(0,Game.Map.Width) from y in Enumerable.Range(0,Game.Map.Height)
                      let t=new Tile(x,y) let p=ToScreen(t)
                      where p.X>300 && p.X<735 && p.Y>360 && p.Y<530 && !Game.Map.IsPlot(t)
                      orderby Math.Abs(p.X-620)+Math.Abs(p.Y-454)
                      select t;
        var site = options.First(t=>FarmGame.TryLoad(Game.Map,saved,CurrentTime,out var copy) && copy.PlaceConstruction(t,CurrentTime));
        int xp = Game.Experience;
        PlaceOnMap(site);
        yield return true;
        Require(Game.GetLand(site)==LandStage.Ready && Game.GetStructureId(site)==id && Game.InventoryCount(id)==0 &&
            Game.Experience==xp+100,"visible placement consumes one gift and grants original 100 XP");
        var foot = ToScreen(site)+new Vector2(0,scene.TileHeight*.5f);
        first = Capture("whale-baby");
        base.OnUpdate(TimeSpan.FromSeconds(.92));
        yield return true;
        Require(Changed(first,ReadFrame(),new((int)foot.X-36,(int)foot.Y-132,73,115))>75,"31198 animation changes the actual placed animal");
        Tap(foot-new Vector2(0,102));
        Require(PlayingFarmSound(247),"touching the finished animal starts the original SOUND_247 voice");
        Require(Game.Experience==xp+100,"cooldown prevents immediate collection");
        testTime=testTime.AddDays(1);
        yield return true;
        Capture("whale-baby-ready");
        int receipts = 0;
        Game.ActionCompleted += (action, item) => { if (action == FarmAction.Collect && item == id) receipts++; };
        var prompt = ProductionFlagAt(site);
        Tap(new(prompt.X + prompt.Width / 2, prompt.Y + prompt.Height / 2));
        Require(PlayingFarmSound(99),"collecting the available output flag plays original UI_020");
        yield return true;
        Require(Game.Experience==xp+150 && !Game.IsProductionReady(site,CurrentTime),"one daily 50-XP harvest");
        Tap(ToScreen(site));
        Require(Game.Experience==xp+150 && receipts==1,"repeat click does not duplicate the harvest or its sound");
        Console.WriteLine("D3D11 beluga: original looping artwork, physical warehouse placement, body voice, flag audio and daily harvest passed. Ordinary Molele animation passed.");
    }

    private int[] ReadFrame()
    {
        var pixels=new int[Width*Height];
        Render.GraphicsDriver.GetImageData(FrameImage,pixels);
        return pixels;
    }

    private static int Changed(int[] before,int[] after,Rect area)
    {
        int count=0;
        for (int y=area.Y;y<area.Y+area.Height;y++)
            for (int x=area.X;x<area.X+area.Width;x++)
                if (before[y*Width+x]!=after[y*Width+x]) count++;
        return count;
    }
}
