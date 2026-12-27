using WindEngine.Input;
using MoleWorld.Client.Scenery;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? NightSceneSession { get; init; }

    private IEnumerable<bool> VerifyNightScene()
    {
        static DateTimeOffset At(int hour,int minute,int second=0)
        {
            var local=new DateTime(2026,1,2,hour,minute,second);
            return new(local,TimeZoneInfo.Local.GetUtcOffset(local));
        }
        int[] duskStages=[0,1,2,3,4,5];
        for (int i=0;i<6;i++)
            Require(ManorNight.Stage(At(19+i/2,i%2*30))==duskStages[i],"dusk half hours");
        Require(ManorNight.Stage(At(4,59))==5 && ManorNight.Stage(At(5,0))==4 &&
            ManorNight.Stage(At(5,30))==3 && ManorNight.Stage(At(6,0))==2 && ManorNight.Stage(At(6,30))==1 &&
            ManorNight.Stage(At(6,59,59))==1 && ManorNight.Stage(At(7,0))==-1,"dawn half hours");
        if (NightSceneSession=="night-scene-reload")
        {
            Require(NightEffectsEnabled,"night preference reopens after process exit");
            testTime=At(22,0).AddDays(1);
            EnterWithPrimaryTouch();
            if (InCampaign) Key(KeyCode.Escape);
            base.OnUpdate(TimeSpan.Zero);
            if (InWiltWarning) Key(KeyCode.Escape);
            yield return true;
            var nightEntry=Capture("entry-night-saved");
            Require(Game.OwnedCount(14512)==1 && Game.OwnedCount(14282)==1,"both restored objects survived the night edit");
            testTime=At(7,0).AddDays(2);
            yield return true;
            VerifyTerrainShade(Capture("entry-next-morning"),nightEntry,(21,36,64));
            testTime=At(22,0).AddDays(2);
            Key((KeyCode)'T'); Tap(new(810,43)); Tap(new(508,523));
            yield return true;
            Require(InManor && Game.Map.Plots.Count==12,"enter the original winter snapshot for its world tree");
            var tree=new Tile(88,35);
            for (int i=0;i<12;i++)
            {
                var v=new Vector2(500,710)-ToScreen(tree);
                if (Math.Abs(v.X)<2 && Math.Abs(v.Y)<45) break;
                var from=new Vector2(512,405);
                var to=from+Vector2.Clamp(v,new(-320,-215),new(320,215));
                InputPoint Point(Vector2 p)=>new(Viewport.Transform.LogicalToPixels(p.X, p.Y));
                Input.Dispatch(InputEvent.Mouse(new(Point(from),InputButtonState.Pressed,InputButtonState.Released,0)));
                Input.Dispatch(InputEvent.Mouse(new(Point(to),InputButtonState.Pressed,InputButtonState.Released,0)));
                Input.Dispatch(InputEvent.Mouse(new(Point(to),InputButtonState.Released,InputButtonState.Released,0)));
                yield return true;
            }
            var foot=ToScreen(tree);
            Require(foot.X>260 && foot.X<750 && foot.Y>350 && foot.Y<830,"world tree is visible");
            // Each iteration renders its source, destination-alpha and additive emitters.
            for(int i=0;i<20;i++){base.OnUpdate(TimeSpan.FromSeconds(.18)); yield return true;}
            Capture("winter-world-tree-night");
            Console.WriteLine("Cold D3D11 process restored night settings and both purchases, entered at 22:00, returned to daylight at 07:00, and rendered the standing 16132 world tree at night in the winter estate.");
            yield break;
        }
        Require(NightEffectsEnabled,"unconfigured title starts with night enabled");
        testTime=At(18,59,59);
        SupplyWarehouseFunds();
        Tap(new(982,725)); Tap(new(905,596)); Tap(new(768,499));
        Require(!NightEffectsEnabled && Storage!.UserData.Read("manor/options.bin") is [2,0,15],"title switch saves night disabled");
        Tap(new(768,499));
        Require(NightEffectsEnabled && Storage!.UserData.Read("manor/options.bin") is [2,4,15],"original night switch selects only night");
        Key(KeyCode.Escape); Key(KeyCode.Escape);
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;

        Tile Place(int id,Vector2 wish)
        {
            byte[] original=Game.Save();
            var sites=from x in Enumerable.Range(1,Game.Map.Width-2) from y in Enumerable.Range(1,Game.Map.Height-2)
                      let t=new Tile(x,y) let pos=ToScreen(t)
                      where Vector2.Distance(pos,wish)<160 && !Game.Map.IsPlot(t)
                      orderby Vector2.DistanceSquared(pos,wish) select t;
            var site=sites.First(t=>FarmGame.TryLoad(Game.Map,original,CurrentTime,out var copy) &&
                copy.SelectConstruction(id) && copy.PlaceConstruction(t,CurrentTime));
            Require(Game.SelectConstruction(id)&&Game.PlaceConstruction(site,CurrentTime),"place "+id);
            for(int i=0;i<120 && Game.GetLand(site)!=LandStage.Ready;i++) base.OnUpdate(TimeSpan.FromSeconds(.2));
            Require(Game.GetLand(site)==LandStage.Ready,"construction finished "+id);
            return site;
        }

        var owl=Place(14512,new(625,529));
        var phoenix=Place(14282,new(775,458));
        var house=Game.Map.Plots.Single(t=>Game.GetStructureId(t)==5001);
        Require(Game.GetUpgradeLevel(house)==2,"starting completed house grade 2");
        yield return true;
        var day=Capture("day-185959");
        testTime=At(19,0);
        yield return true;
        var dusk=Capture("dusk-190000");
        var pool = Render.RenderTargets;
        long firstHits = pool.Statistics.Hits;
        Require(pool.Statistics.InUse == 0 && pool.Statistics.Idle > 0, "Night composite returned its target.");
        VerifyTerrainShade(day,dusk,(114,121,133));
        testTime=At(21,30);
        yield return true;
        var deep=Capture("night-2130");
        Require(pool.Statistics.InUse == 0 && pool.Statistics.Hits > firstHits, "Same-size night frame reuses its target.");
        VerifyTerrainShade(day,deep,(21,36,64));
        int sameHud=0;
        for (int y=10;y<120;y+=2)
            for (int x=15;x<172;x+=2)
                if (day[y*Width+x]==deep[y*Width+x]) sameHud++;
        Require(sameHud>2500,"player portrait and level HUD retain their colours");
        var houseArt=ManorCatalog.Default.FindItem(5001)!;
        var houseFoot=ToScreen(house)+new Vector2(0,45);
        Vector2 LampPoint(Vector2 foot,bool flip)
        {
            using var content=new MoleWorld.Client.ManorContent(Resources);
            var art=content.Catalog.Structure(5001,2)!.Value.Source;
            float anchor=(float)houseArt.SizeX/(houseArt.SizeX+houseArt.SizeY);
            return new(MathF.Round(foot.X-art.Width*(flip?1-anchor:anchor))+(flip?48:134),
                MathF.Round(foot.Y)-(flip?104:103));
        }
        Vector2 lamp=LampPoint(houseFoot,false);
        int source=day[(int)lamp.Y*Width+(int)lamp.X];
        Require(IsLit(deep,(int)lamp.X,(int)lamp.Y,source),"5001_2 light at original normal iPad window");
        var owlFoot=ToScreen(owl)+new Vector2(0,15);
        var phoenixFoot=ToScreen(phoenix)+new Vector2(0,15);
        base.OnUpdate(TimeSpan.FromSeconds(.48));
        yield return true;
        var next=Capture("night-owl-motion");
        Require(Changed(deep,next,new((int)owlFoot.X-35,(int)owlFoot.Y-111,70,104))>20,"night owl's second animated pose");

        Key((KeyCode)'E'); Tap(ToScreen(house));
        Require(EditingObject,"starting house selected for a night edit");
        TapEditTool(1);
        yield return true;
        var flipped=Capture("night-edit-flipped");
        // Flipping in place keeps the starting house's authored foot until it is moved.
        var turned=LampPoint(houseFoot,true);
        Require(IsLit(flipped,(int)turned.X,(int)turned.Y,0),"flipped preview shows 48,104 window");
        var candidates=from x in Enumerable.Range(1,Game.Map.Width-2) from y in Enumerable.Range(1,Game.Map.Height-2)
                       let t=new Tile(x,y) let pos=ToScreen(t)
                       where pos.X>325 && pos.X<750 && pos.Y>350 && pos.Y<580 && Vector2.Distance(pos,ToScreen(house))>150
                       orderby Vector2.DistanceSquared(pos,new(480,405)) select t;
        var destination=candidates.First(t=>Game.CanPreviewPlacement(house,t,5001,true,false));
        DragBuilding(house,destination);
        yield return true;
        var moved=Capture("night-edit-moved");
        var movedLamp=LampPoint(ToScreen(destination)+new Vector2(0,15),true);
        Require(PreviewTile==destination && IsLit(moved,(int)movedLamp.X,(int)movedLamp.Y,0),"the flipped window follows the drag");
        TapEditTool(0);
        Require(Game.IsFlipped(destination) && Game.GetStructureId(house)==0 && Game.GetStructureId(destination)==5001,"night edit commits one house");
        Key(KeyCode.Escape);
        yield return true;
        var committed=Capture("night-edit-committed");
        Require(IsLit(committed,(int)movedLamp.X,(int)movedLamp.Y,0),"committed window retains its offset");
        Key((KeyCode)'E');Tap(ToScreen(destination));TapEditTool(1);DragBuilding(destination,house);TapEditTool(0);Key(KeyCode.Escape);
        testTime=At(6,59,59).AddDays(1);
        yield return true;
        VerifyTerrainShade(day,Capture("dawn-065959"),(94,102,116));
        testTime=At(7,0).AddDays(1);
        yield return true;
        VerifyTerrainShade(day,Capture("day-070000"),(128,128,128));
        pool.Trim();
        Require(pool.Statistics.IdleBytes == 0 && pool.Statistics.InUseBytes == 0, "No stale night targets after sunrise and trim.");
        File.WriteAllLines(Path.Combine(images,"anchors.txt"),[
            $"house {lamp.X} {lamp.Y}",$"house-preview-flipped {turned.X} {turned.Y}",$"moved-flipped {movedLamp.X} {movedLamp.Y}",
            $"owl-foot {owlFoot.X} {owlFoot.Y}",$"phoenix-foot {phoenixFoot.X} {phoenixFoot.Y}"]);
        Console.WriteLine("Night-scene D3D11 passed. Local-clock boundaries, captured world shading, unshaded HUD, 5001_2 lights, owl playback, original edit flip and sunrise.");
    }

    private static bool IsLit(int[] frame,int x,int y,int original)
    {
        int p=frame[y*Width+x];
        return (p&255)>40+(original&255)*42/255 && ((p>>8)&255)>25+((original>>8)&255)*72/255;
    }

    private static void VerifyTerrainShade(int[] day,int[] output,(int R,int G,int B) c)
    {
        int same=0,total=0;
        for(int y=175;y<655;y+=7)
            for(int x=25;x<990;x+=7)
            {
                var i=y*Width+x;
                int a=day[i], b=output[i];
                bool Match(int shift,int tint) => Math.Abs(((b>>shift)&255)-Math.Min(255,2*((a>>shift)&255)*tint/255))<=3;
                if (Match(0,c.R)&&Match(8,c.G)&&Match(16,c.B)) same++;
                total++;
            }
        Require(same>.70*total,$"map colour {c}: {same}/{total} stable world pixels follow the original blend");
    }
}
