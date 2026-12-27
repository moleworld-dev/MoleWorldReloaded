using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Reflection;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool MoonflowerSession { get; init; }

    private IEnumerable<bool> VerifyMoonflower()
    {
        const int day = 3112, night = 3113;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var objects = scene.InitialObjects.Select(o => o.Id switch
        {
            FarmGame.LandId => o with { Id = 2001, Crop = 0 },
            6001 => o with { Id = FarmGame.FlowerStudioId },
            _ => o
        }).ToArray();
        Tile bed = objects.Single(o => o.Id == 2001).Site;
        Tile studio = objects.Single(o => o.Id == FarmGame.FlowerStudioId).Site;
        static DateTimeOffset Local(int date, int hour, int minute, int second = 0)
        {
            var wall = new DateTime(2026,1,date,hour,minute,second);
            return new(wall, TimeZoneInfo.Local.GetUtcOffset(wall));
        }
        testTime = Local(7,18,59,59);
        var initial = FarmGame.CreateEstate(scene.Map, testTime, objects);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(initial,9_500_000);
        // Each original recipe needs six of its respective moonflower. Supply only five of each.
        var stock = (Dictionary<int,int>)typeof(FarmGame).GetField("produce",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(initial)!;
        stock[day]=5; stock[night]=5; stock[3109]=12; stock[3104]=6;
        initial.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) initial.ReadAchievement(medal.Id);
        typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(initial,20);
        Storage.UserData.Write("manor/home.bin",initial.Save());
        Storage.UserData.Write("manor/home-level.bin",BitConverter.GetBytes(initial.Level));

        void NightSwitch(bool enabled)
        {
            Tap(new(982,725)); Tap(new(905,596)); Tap(new(768,499));
            Require(NightEffectsEnabled == enabled, "the real title settings changed night effects");
            Key(KeyCode.Escape); Key(KeyCode.Escape);
            Tap(new(512,686));
            if (InCampaign) Key(KeyCode.Escape);
        }
        void At(DateTimeOffset time)
        {
            Require(time>=testTime,"the test clock only moves forward");
            testTime = time;
            base.OnUpdate(TimeSpan.FromMilliseconds(40));
        }
        void Choose()
        {
            Tap(ToScreen(bed));
            for(int i=0; ChoosingSeed && FocusedFieldSeedId != day && i<32; i++) Key(KeyCode.Down);
            Require(ChoosingSeed && FocusedFieldSeedId == day,"the original flower-bed picker selects the moonflower seed");
        }
        void Pay()
        {
            int shells = Game.BonusCurrency;
            Key(KeyCode.Return);
            Require(Game.BonusCurrency==shells && Game.GetPlantId(bed)==0,"a premium seed awaits purchase confirmation");
            Tap(new(447,464));
            Require(InManor && Game.BonusCurrency==shells-2 && Game.GetPlantId(bed)==day,"one confirmed seed costs two shells");
            // The seed cost floats for three seconds of rendered time, independently from crop growth.
            for(int i=0;i<30;i++) base.OnUpdate(TimeSpan.FromSeconds(.12));
        }
        Vector2 Foot() => ToScreen(bed)+scene.BedFoot(bed)-scene.Center(bed);
        var allSeeds = ManorCatalog.Default.Items.Where(i=>FarmGame.SeedFitsBed(2001,i) && i.HasPrice && !i.Fields.ContainsKey("invalid"))
            .OrderBy(i=>i.Level).ThenBy(i=>i.Id).ToArray();
        int index = Array.FindIndex(allSeeds,i=>i.Id==day);
        int row = 100+179*index-Math.Clamp(179*index,0,allSeeds.Length*179-668);
        Rect Scaled(ArtRegion region, int cx, int cy, float scale)
        {
            int w=(int)MathF.Round(region.Source.Width*scale),h=(int)MathF.Round(region.Source.Height*scale);
            return new(cx-w/2,cy-h/2,w,h);
        }
        void Icon(int[] frame,int id,int cx,int cy,float scale,string label)
        {
            var region=art.Catalog.Icon(id)!.Value;
            MatchMapArt(art,frame,region,Scaled(region,cx,cy,scale),null,label);
        }
        void SeedPage(int[] frame,int id,int experience)
        {
            var icon = art.Catalog.Icon(id)!.Value;
            Icon(frame,id,802,row+97,Math.Min(1,130f/Math.Max(icon.Source.Width,icon.Source.Height)),"seed picker");
            using var hud = new ManorHud(Fonts,art);
            using var text = Render.GraphicsDriver.CreateRenderTarget(78,40);
            var g=Render.CreateGraphics(text);
            g.Clear(Color.Black);
            const int font = 16; // FlowerCropViewLayer table:cellAtIndex: (0x1e09f8), iPad.
            hud.Text(g,experience.ToString(),0,0,font,new(255,255,204));
            int[] pixels=new int[78*40]; Render.GraphicsDriver.GetImageData(text,pixels);
            int hits=0, n=0, top=row+127-hud.LineHeight(font)/2;
            for(int y=0;y<40;y++) for(int x=0;x<78;x++)
            {
                int p=pixels[y*78+x];
                if ((p&255)<245) continue;
                n++;
                if (IsImageColor(frame[(top+y)*Width+939+x],p,12)) hits++;
            }
            Require(n>=32 && hits>=.97*n,$"the actual seed list displays its base {experience} XP ({hits}/{n})");
        }
        using var markerData = JsonDocument.Parse(art.Data("FieldFlowerRegions"));
        void World(int[] frame,int id,bool mature,(int R,int G,int B)? tint,bool fullNightFlag=false)
        {
            Vector2 f=Foot();
            var flower=art.Catalog.Stage(id,mature ? "mature":"growing")!.Value;
            Rect pos = new((int)MathF.Round(f.X-flower.Source.Width*.5f),(int)MathF.Round(f.Y-flower.Source.Height),
                flower.Source.Width,flower.Source.Height);
            var other=art.Catalog.Stage(id==day?night:day,mature?"mature":"growing");
            MatchMapArt(art,frame,flower,pos,tint,$"map {(mature?"mature":"last growing phase")} {id}",other);
            if (!mature) return;
            var value=markerData.RootElement.GetProperty(id.ToString());
            var symbol=fullNightFlag ? art.Catalog.Icon(night)!.Value :
                new ArtRegion("FieldFlowerMarks",new(value[0].GetInt32(),value[1].GetInt32(),value[2].GetInt32(),value[3].GetInt32()));
            var flag=CropFlagAt(bed);
            float scale=Math.Min((float)flag.Width/symbol.Source.Width,flag.Height*.5f/symbol.Source.Height);
            int w=(int)MathF.Round(symbol.Source.Width*scale),h=(int)MathF.Round(symbol.Source.Height*scale);
            MatchMapArt(art,frame,symbol,new(flag.X+(flag.Width-w)/2,flag.Y+(int)MathF.Round(flag.Height*.1f),w,h),
                tint,$"maturity flag {id} {(fullNightFlag?"full":"small")}");
        }
        void Harvest(int id,int xp)
        {
            int before=Game.Experience, coins=Game.Coins, shells=Game.BonusCurrency;
            int plainJade=Game.CouponCount(ManorCoupons.LastId);
            int beforeHarvest=Game.Harvested, other=id==day ? night:day, otherCount=Game.InventoryCount(other);
            var flag=CropFlagAt(bed);
            Tap(new(flag.X+flag.Width/2,flag.Y+flag.Height/2));
            Require(Game.GetPlantId(bed)==0 && Game.InventoryCount(id)==6 && Game.InventoryCount(other)==otherCount &&
                Game.Experience==before+xp && Game.Harvested==beforeHarvest+1 && Game.Coins==coins && Game.BonusCurrency==shells,
                $"field {id} credited one matching ingredient and {xp} XP once (received {Game.Experience-before}, {Game.InventoryCount(id)} in bag)");
            Console.WriteLine($"Harvest {id}: XP {before} -> {Game.Experience}, stock 5 -> 6, other {other} remains {otherCount}.");
            Require(Game.CouponCount(ManorCoupons.LastId)==plainJade+1,"every flower gives exactly one plain jade");
            frameClockPaused=true;
        }
        void Payout(int[] frame,int xp,(int R,int G,int B)? shade=null)
        {
            frameClockPaused=false;
            var foreground=new HashSet<int>();
            MatchMapAmount(art,frame,Foot()-new Vector2(18,30),"FieldXp","+"+xp,foreground,shade:shade);
            MatchMapAmount(art,frame,Foot()-new Vector2(18,54),"FieldFlower","+1",foreground,shade:shade);
            // During the initial 100 ms the guaranteed coupon rests at the flower's screen position.
            // Verify the exposed gemstone and where the later harvest sprites overlap it in this same frame.
            using var original=Render.GraphicsDriver.CreateRenderTarget(48,52);
            var g=Render.CreateGraphics(original);
            g.Clear(new Color(0,0,0,0));
            g.DrawImage(art.Picture("CouponAtlas"),new Rect(0,0,48,52),art.CouponRegions["100014"]);
            int[] samples=new int[48*52];
            Render.GraphicsDriver.GetImageData(original,samples);
            var center=ToScreen(bed)-new Vector2(0,28);
            int x0=(int)center.X-24,y0=(int)center.Y-26;
            int exposed=0, matched=0, covered=0, occluded=0;
            for(int y=0;y<52;y++)
            for(int x=0;x<48;x++)
            {
                int src=samples[y*48+x];
                if ((uint)src>>24!=255 || Math.Min(src&255,Math.Min(src>>8&255,src>>16&255))<120) continue;
                if (shade is {} s)
                    src=Math.Min(255,2*(src&255)*s.R/255) | (Math.Min(255,2*(src>>8&255)*s.G/255)<<8) |
                        (Math.Min(255,2*(src>>16&255)*s.B/255)<<16);
                int at=(y0+y)*Width+x0+x;
                bool same=IsImageColor(frame[at],src,5);
                if(foreground.Contains(at)) { covered++; if(!same) occluded++; }
                else { exposed++; if(same) matched++; }
            }
            Require(exposed>120 && matched>=exposed*.96 && covered>25 && occluded>=covered*.70,
                $"plain jade beneath harvest: original {matched}/{exposed} exposed, {occluded}/{covered} occluded");
            Console.WriteLine($"Plain jade (100014), {(shade.HasValue?"night tint":"daylight")}: {matched}/{exposed} exposed " +
                $"original pixels, {occluded}/{covered} beneath verified harvest sprites. Bank +1.");
        }
        IEnumerable<bool> Craft(int ingredient,int recipe,string prefix)
        {
            Tap(ToScreen(studio)); yield return true;
            int ordinal=FarmGame.BouquetRecipes.ToList().FindIndex(r=>r.Id==recipe);
            Require(!InManor && ordinal>=0 && Game.CanComposeBouquet(recipe),"open the original flower studio with the final material");
            Key(KeyCode.Right);
            for(int i=0;i<ordinal;i++) Key(KeyCode.Down);
            yield return true;
            var ingredients=Capture(prefix+"-recipe");
            Icon(ingredients,ingredient,420,674,.5625f,"studio recipe ingredient");
            var definition=FarmGame.BouquetRecipes[ordinal];
            Require(definition.Materials.SequenceEqual(new FlowerIngredient[]{new(ingredient,6),new(3109,6),new(3104,3)}),
                "original recipe contains six of its specific moonflower, six white roses, and three yellow tulips");
            int roses=Game.InventoryCount(3109),tulips=Game.InventoryCount(3104), other=ingredient==day?night:day,otherCount=Game.InventoryCount(other);
            Tap(new(878,680)); yield return true;
            Require(Game.InventoryCount(recipe)==1 && Game.InventoryCount(ingredient)==0 && Game.InventoryCount(other)==otherCount &&
                Game.InventoryCount(3109)==roses-6 && Game.InventoryCount(3104)==tulips-3,"craft spends the matching variant and leaves the other untouched");
            Capture(prefix+"-crafted");
            Tap(new(980,45));
            Require(InManor,"close the studio");
        }

        Require(NightEffectsEnabled,"night effects are on in a new local profile");
        Tap(new(512,686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(Game.Level==39 && !Game.CanComposeBouquet(3222) && !Game.CanComposeBouquet(3223),
            "both recipes lack their sixth specific flower in the level-39 estate");
        Choose(); yield return true;
        SeedPage(Capture("01-seeds-day"),day,1100);
        At(Local(7,19,0)); yield return true;
        SeedPage(Capture("02-seeds-night"),night,2200);
        At(Local(7,19,5)); Pay(); yield return true;
        var first=Game.FieldWorkers[bed];
        At(DateTimeOffset.FromUnixTimeMilliseconds(first.GrowsAt+18*3600000L)); yield return true;
        At(Local(8,18,59,59));
        Tap(ToScreen(bed)); yield return true;
        Require(ReadingCrop,"tap the growing moonflower to open its original detail panel");
        var detailDay=Capture("03-open-detail-day");
        Icon(detailDay,day,854,234,1,"growing detail original 3112.png");
        World(detailDay,day,false,null);
        At(Local(8,19,0)); yield return true;
        Require(ReadingCrop,"the detail stays open through dusk");
        var detailNight=Capture("04-open-detail-dusk");
        Icon(detailNight,day,854,234,1,"same open detail after dusk");
        World(detailNight,day,false,(114,121,133));
        At(DateTimeOffset.FromUnixTimeMilliseconds(first.EndsAt)); yield return true;
        Require(InManor && Game.GetPlot(bed,testTime)==CropStage.Mature,"maturity dismisses the growing panel");
        World(Capture("05-mature-evening"),night,true,(114,121,133),fullNightFlag:true);
        At(Local(9,6,59,59)); yield return true;
        World(Capture("06-mature-before-sunrise"),night,true,(94,102,116),fullNightFlag:true);
        At(Local(9,7,0)); yield return true;
        World(Capture("07-mature-sunrise"),day,true,null);
        Harvest(day,1298); yield return true;
        Payout(Capture("08-day-harvest"),1298);
        // Let both optional coupon pickups complete before planting the following day's crop.
        for(int i=0;i<50;i++) base.OnUpdate(TimeSpan.FromSeconds(.12));
        foreach(bool frame in Craft(day,3222,"09-day")) yield return frame;

        At(Local(9,7,1)); Choose(); Pay(); yield return true;
        At(Local(10,18,59,59)); yield return true;
        World(Capture("10-mature-before-dusk"),day,true,null);
        At(Local(10,19,0)); yield return true;
        World(Capture("11-mature-dusk"),night,true,(114,121,133));
        Key(KeyCode.Escape); NightSwitch(false); yield return true;
        World(Capture("12-night-option-off"),day,true,null);
        Key(KeyCode.Escape); NightSwitch(true); yield return true;
        World(ReadFrame(),night,true,(114,121,133));
        At(Local(10,22,0)); yield return true;
        Harvest(night,2596); yield return true;
        Payout(Capture("13-night-harvest"),2596,(21,36,64));
        foreach(bool frame in Craft(night,3223,"14-night")) yield return frame;
        var saved=ReadIslandEstate();
        Require(saved.InventoryCount(3222)==1 && saved.InventoryCount(3223)==1 && saved.InventoryCount(day)==0 &&
            saved.InventoryCount(night)==0 && saved.GetPlantId(bed)==0 && saved.Experience==Game.Experience && saved.BonusCurrency==16,
            "the actual estate save retains both completed bouquets, two seed purchases, and the empty bed");
        Console.WriteLine($"One bed {bed}, studio {studio}, two original products 3222/3223 retained, 20 -> 16 shells. Local time zone: {TimeZoneInfo.Local.Id}.");
    }

    private void MatchMapArt(ManorContent art,int[] frame,ArtRegion source,Rect dest,(int R,int G,int B)? tint,string label,
        ArtRegion? alternative=null)
    {
        using var target=Render.GraphicsDriver.CreateRenderTarget(dest.Width,dest.Height);
        var g=Render.CreateGraphics(target);
        g.Clear(new Color(0,0,0,0));
        source.Draw(g,art,new(0,0,dest.Width,dest.Height));
        int[] pixels=new int[dest.Width*dest.Height];
        Render.GraphicsDriver.GetImageData(target,pixels);
        int[]? other=null;
        if (alternative is {} differentForm)
        {
            g.Clear(new Color(0,0,0,0));
            differentForm.Draw(g,art,new(0,0,dest.Width,dest.Height));
            other=new int[pixels.Length];
            Render.GraphicsDriver.GetImageData(target,other);
        }
        int n=0,hits=0;
        for(int y=1;y<dest.Height-1;y+=2)
        for(int x=1;x<dest.Width-1;x+=2)
        {
            int p=pixels[y*dest.Width+x];
            if ((uint)p>>24<253) continue;
            // In this original village cell the player and other residents stand in front of the left flowers.
            if (other != null && x<dest.Width/2) continue;
            if (other != null && IsImageColor(p,other[y*dest.Width+x],25)) continue;
            if (tint is {} s)
            {
                int Shade(int channel,int factor) => Math.Min(255,2*channel*factor/255);
                p=Shade(p&255,s.R)|Shade(p>>8&255,s.G)<<8|Shade(p>>16&255,s.B)<<16;
            }
            n++;
            if (IsImageColor(frame[(dest.Y+y)*Width+dest.X+x],p,7)) hits++;
        }
        Require(n>15 && hits>=.73*n,$"{label} source at {dest.X},{dest.Y}: {hits}/{n}");
        Console.WriteLine($"{label} original image: {hits}/{n} pixels.");
    }

    private static bool IsImageColor(int actual,int expected,int tolerance) =>
        Math.Abs((actual&255)-(expected&255))<=tolerance &&
        Math.Abs((actual>>8&255)-(expected>>8&255))<=tolerance &&
        Math.Abs((actual>>16&255)-(expected>>16&255))<=tolerance;
}
