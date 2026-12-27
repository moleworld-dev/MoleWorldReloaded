using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? TillingSession { get; init; }

    private IEnumerable<bool> VerifyLandTilling(bool cold)
    {
        const int landId = FarmGame.LandId;
        var item = ManorCatalog.Default.FindItem(landId)!;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        string archived = Path.Combine(runRoot, "paid-field-before-arrival.bin");
        string expected = Path.Combine(runRoot, "land-tilling-balances.txt");
        int[] record = cold ? File.ReadAllLines(expected).Select(int.Parse).ToArray() : [];
        testTime = new(2026, 1, 8, 12, 0, 0, TimeSpan.FromHours(8));
        SetActive(true);
        PrepareResidentCampaign();
        if (cold)
        {
            // This branch starts from the first process's real save written before the worker reached the field.
            Storage.UserData.Write("manor/home.bin", File.ReadAllBytes(archived));
            testTime = testTime.AddSeconds(30);
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        if (InMainQuestDialog) Tap(new(893, 703));
        yield return true;
        Require(InManor, "the title opens the original home estate");
        Vector2 ScreenFoot(Vector2 world) => world - scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
        void At(long unix)
        {
            testTime = DateTimeOffset.FromUnixTimeMilliseconds(unix);
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
        }

        if (cold)
        {
            Tile loaded = new(record[0], record[1]);
            long opened = testTime.ToUnixTimeMilliseconds();
            At(opened+99); yield return true;
            Require(Game.GetLand(loaded) == LandStage.Building && Game.Coins == record[2] &&
                Game.Experience == record[3] - 10 && !TillingResidents.Any(r => r.Site == loaded),
                "the saved field stays unfinished during the original 100ms load callback");
            At(opened+100);
            yield return true;
            Require(Game.GetLand(loaded) == LandStage.Ready && Game.GetStructureId(loaded) == landId &&
                !Game.PlowWorkers.ContainsKey(loaded) && !TillingResidents.Any(r => r.Site == loaded) &&
                Game.Coins == record[2] && Game.Experience == record[3] && Game.BonusCurrency == record[4] &&
                Game.AvailableResidentCount == record[5] && Game.QuestProgress == record[6],
                "opening an unfinished paid field completes it once, without replaying the resident animation");
            Tap(ToScreen(loaded)); yield return true;
            Require(ChoosingSeed && Game.GetPlantId(loaded) == 0, "the recovered empty plot opens the real crop selector");
            MatchScreenArt(Capture("07-restored-field-seeds"), "FieldCrops", 772, 11, 6);
            Tap(new(979,44)); yield return true;
            var disk = ReadIslandEstate();
            Require(disk.GetLand(loaded) == LandStage.Ready && disk.GetStructureId(loaded) == landId &&
                disk.PlowWorkers.Count == 0 && disk.Coins == record[2] && disk.Experience == record[3] &&
                disk.QuestProgress == record[6] && disk.AvailableResidentCount == record[5],
                "the recovered save and another load leave balance, one completion and the available workforce intact");
            Console.WriteLine($"Cold load of the first process's paid state 1: land {loaded}, beans {disk.Coins}, XP {disk.Experience}, " +
                $"workers {disk.AvailableResidentCount}, quest progress {disk.QuestProgress}; opening the picker and deserializing again paid nothing.");
            yield break;
        }

        int beans = Game.Coins, xp = Game.Experience, shells = Game.BonusCurrency, workers = Game.AvailableResidentCount;
        int owned = Game.OwnedCount(landId), progress = Game.QuestProgress;
        Require(item.CostGold == 10 && item.RewardExperience == 10 && item.ShopType == 1 && item.ShopSubType == 2,
            "the original shop table lists the first-level crop bed for ten beans and ten completion XP");
        Tap(new(946,711)); SelectStoreItem(landId); yield return true;
        Capture("01-shop-land");
        Tap(new(266,683)); yield return true;
        Require(InManor && EditingObject && Game.SelectedConstructionId == landId && Game.Coins == beans,
            "the shop's buy button opens the field placement preview before charging");
        Tile site = new Tile[] { new(95,18), new(94,18), new(93,20), new(92,22) }
            .First(t => Game.CanPreviewPlacement(null,t,landId,false,false));
        Tile blocked = scene.InitialObjects.Single(o => o.Id == landId).Site;
        var soil = art.Catalog.World(landId)!.Value;
        if (PreviewTile is {} origin && origin != site) DragBuilding(origin,site);
        yield return true;
        int[] valid = Capture("02-field-preview");
        DragBuilding(site, blocked); yield return true;
        Require(PreviewTile == blocked && !Game.CanPreviewPlacement(null,blocked,landId,false,false) && Game.Coins == beans,
            "the existing field is an invalid placement site");
        int[] invalid = Capture("02a-occupied-field-preview");
        Vector2 AtFoot(Tile t) => ScreenFoot(scene.BedFoot(t));
        MatchPlacementPreview(art, soil, AtFoot(site), invalid, valid, true);
        MatchPlacementPreview(art, soil, AtFoot(blocked), valid, invalid, false);
        DragBuilding(blocked,site); yield return true;
        Require(PreviewTile == site && Game.Coins == beans && Game.OwnedCount(landId) == owned,
            "moving the preview does not buy the parcel");
        var confirm = EditToolRect(0);
        MatchScreenArt(ReadFrame(), "EditConfirm", confirm.X, confirm.Y, 8);
        TapEditTool(0); yield return true;
        Require(Game.PlowWorkers.TryGetValue(site, out var placed) && placed.OrderedAt == CurrentTime.ToUnixTimeMilliseconds() &&
            Game.GetLand(site) == LandStage.Building && Game.Coins == beans - 10 && Game.Experience == xp &&
            Game.QuestProgress == progress, "the green check buys one unfinished field, with no early XP or completion");
        Require(EditingObject && PreviewTile != site && Game.SelectedConstructionId == landId,
            "the next plot is offered beside the first while the resident is on the way");
        Capture("02b-repeat-land");
        TapEditTool(2);
        yield return true;
        long ordered = Game.PlowWorkers[site].OrderedAt;
        MatchMapAmount(art, Capture("02b-purchased-minus-ten"), AtFoot(site) - new Vector2(18,69), "FieldGold","-10");
        At(ordered + 99); yield return true;
        Require(Game.PlowWorkers[site].Route.Count == 0 && !TillingResidents.Any(r => r.Site == site),
            "the 100ms assignment delay is respected");
        At(ordered + 100); yield return true;
        var job = Game.PlowWorkers[site];
        Require(job.ObjectId == landId && job.DispatchedAt >= ordered + 100 && job.ArrivesAt > job.DispatchedAt &&
            job.EndsAt == job.ArrivesAt + 1500 && job.Route.Count > 0 && Game.AvailableResidentCount == workers - 1,
            "a resident gets the field order and reserves the full original 36 animation ticks after arrival");
        var start = TillingResidents.Single(r => r.Key == job.Key);
        // At the exact midpoint the opening spinach sign covers the worker's alarm.
        long onRoute = job.DispatchedAt + (job.ArrivesAt-job.DispatchedAt) * 7 / 10;
        At(onRoute); yield return true;
        var walking = TillingResidents.Single(r => r.Key == job.Key);
        float walked = Vector2.Distance(start.Position,walking.Position);
        Require(walking.Action is 2 or 6 && walked > 4 && walking.Site == site && walking.BedId == landId,
            "the dispatched resident moves across the estate to this paid parcel");
        Vector2 fieldFoot = AtFoot(site);
        int[] route = Capture("03-land-and-resident-clocks");
        MatchScreenArt(route,soil.Id,(int)MathF.Round(fieldFoot.X-soil.Source.Width*.5f),
            (int)MathF.Round(fieldFoot.Y-soil.Source.Height),6,soil.Source);
        double groundAge = (onRoute-ordered-100)/1000d;
        float upward = (float)((1-Math.Abs(groundAge/.8%2-1))*.2*soil.Source.Height);
        MatchDispatchClock(art,route,fieldFoot-new Vector2(0,soil.Source.Height*.5f+upward),groundAge,.8,1,"Field");
        MatchCandyClock(art,route,ScreenFoot(walking.Position)+new Vector2(20,-96),(onRoute-job.DispatchedAt)/1000d,true);
        byte[] liveSave = Storage.UserData.Read("manor/home.bin")!;
        File.WriteAllBytes(archived,liveSave);
        const int hour = 3600000;
        bool resumedAfterPause = false;
        Loop.Post(() =>
        {
            SetActive(false);
            At(onRoute+hour);
            Require(!IsActive && Game.PlowsPaused && Game.GetLand(site) == LandStage.Building &&
                Game.AvailableResidentCount == workers-1 && Game.Experience == xp && Game.QuestProgress == progress &&
                Vector2.Distance(TillingResidents.Single(r => r.Key == job.Key).Position,walking.Position) < .1f,
                "losing focus freezes the worker in place for one hour of wall time without early completion");
            SetActive(true);
            resumedAfterPause = true;
        });
        while (!resumedAfterPause) yield return true;
        base.OnUpdate(TimeSpan.FromMilliseconds(20)); yield return true;
        var resumed = Game.PlowWorkers[site];
        Require(IsActive && !Game.PlowsPaused && resumed.ArrivesAt == job.ArrivesAt+hour &&
            resumed.EndsAt == job.EndsAt+hour && Game.GetLand(site) == LandStage.Building && Game.Experience == xp &&
            Vector2.Distance(TillingResidents.Single(r => r.Key == job.Key).Position,walking.Position) < .1f,
            "the first active frame resumes the same worker at the same foot position with its remaining travel time");
        job = resumed;
        At(job.ArrivesAt-1); yield return true;
        Require(Game.GetLand(site) == LandStage.Building && Game.Experience == xp && Game.QuestProgress == progress,
            "the field has not completed one millisecond before physical arrival");
        At(job.ArrivesAt); yield return true;
        Require(Game.GetLand(site) == LandStage.Ready && Game.OwnedCount(landId) == owned+1 &&
            Game.Experience == xp+10 && Game.QuestProgress == progress+1 && Game.Coins == beans-10 &&
            Game.AvailableResidentCount == workers-1 && TillingResidents.Single(r => r.Key == job.Key).Action == 11,
            "arrival completes the parcel, pays its ten XP and advances the opening quest once while the resident keeps working");
        At(job.ArrivesAt+400); yield return true;
        var tiller = TillingResidents.Single(r => r.Key == job.Key);
        int[] action = Capture("04-tilling-original-action");
        var foregroundPixels = new HashSet<int>();
        MatchMapAmount(art,action,AtFoot(site) - new Vector2(18,45),"FieldXp","+10",foregroundPixels);
        MatchMapAmount(art,action,AtFoot(site) - new Vector2(18,69),"FieldGold","-10",foregroundPixels,verify:false);
        MatchActorFrame(art,action,ScreenFoot(tiller.Position),"Actor_mole_data","Actor_mole",[11],foregroundPixels);
        Tap(ToScreen(site)); yield return true;
        Require(ChoosingSeed && Game.AvailableResidentCount == workers-1 && Game.GetPlantId(site) == 0,
            "the owner can select seeds while the resident finishes the original tilling action");
        MatchScreenArt(Capture("05-choice-before-worker-returns"), "FieldCrops",772,11,6);
        Tap(new(979,44)); yield return true;
        At(job.EndsAt-1); yield return true;
        Require(Game.AvailableResidentCount == workers-1, "the resident remains assigned through the last millisecond of action 11");
        At(job.EndsAt); yield return true;
        Require(Game.AvailableResidentCount == workers && !Game.PlowWorkers.ContainsKey(site) &&
            !TillingResidents.Any(r => r.Site == site) && Game.Experience == xp+10 && Game.Coins == beans-10 &&
            Game.BonusCurrency == shells && Game.QuestProgress == progress+1,
            "finishing the animation returns only the resident and never pays the completion a second time");
        Capture("06-finished-empty-land");
        File.WriteAllLines(expected, new[] {site.X,site.Y,Game.Coins,Game.Experience,shells,workers,Game.QuestProgress}.Select(v=>v.ToString()));
        Console.WriteLine($"Land {landId} at {site}, {beans}->{Game.Coins} beans. Dispatch +{job.DispatchedAt-job.OrderedAt}ms, " +
            $"{job.Route.Count} route tiles, moved {walked:F1}px; one hour inactive preserved position within 0.1px. Active travel to arrival +{job.ArrivesAt-job.OrderedAt}ms. XP {xp}->{Game.Experience}, " +
            $"quest {progress}->{Game.QuestProgress}. Seed list opened during action 11. Returned worker at arrival+1500ms: {workers-1}->{workers}.");
    }

    private void MatchPlacementPreview(ManorContent art, ArtRegion region, Vector2 foot, int[] background, int[] frame,
        bool valid, float anchor = .5f, bool mirrored = false)
    {
        var texture = art.Picture(region.Id);
        var src = new int[texture.Width * texture.Height];
        Render.GraphicsDriver.GetImageData(texture,src);
        int left=(int)MathF.Round(foot.X-region.Source.Width*(mirrored ? 1-anchor : anchor)), top=(int)MathF.Round(foot.Y-region.Source.Height);
        int tested=0, same=0;
        for (int y=1; y<region.Source.Height; y+=2)
        for (int x=1; x<region.Source.Width; x+=2)
        {
            int original=src[(region.Source.Y+y)*texture.Width+region.Source.X+(mirrored ? region.Source.Width-1-x : x)];
            if ((uint)original>>24!=255) continue;
            int spot=(top+y)*Width+left+x, backdrop=background[spot], actual=frame[spot];
            bool hit=true;
            for (int ch=0; ch<3; ch++)
            {
                int shift=ch*8, tint=(ch==0)!=valid ? 255 : 0;
                int source=((original>>shift)&255)*tint/255;
                // VerifyEditing also runs at midnight after a 12-hour ranch cooldown.
                // The backdrop was captured after the night blend, the source atlas was not.
                if (testTime.LocalDateTime.Hour == 0)
                    source = source * 2 * (ch == 0 ? 21 : ch == 1 ? 36 : 64) / 255;
                int expected=(source*192+((backdrop>>shift)&255)*63+127)/255;
                hit &= Math.Abs(((actual>>shift)&255)-expected)<=5;
            }
            tested++;
            if(hit) same++;
        }
        Require(tested>100 && same>=tested*.80,$"{region.Id} placement {(valid ? "cyan" : "red")} alpha 192: {same}/{tested} original samples at {foot}");
        Console.WriteLine($"{region.Id} preview {(valid ? "cyan" : "red")} alpha 192/255: {same}/{tested} opaque original samples.");
    }

    private void MatchMapAmount(ManorContent art, int[] frame, Vector2 anchor, string icon, string amount,
        HashSet<int>? foreground = null, bool verify = true, (int R,int G,int B)? shade = null, bool absent = false)
    {
        var (red,green,blue,tint)=icon switch
        {
            "FieldXp" => (0,255,255,"cyan"),
            "FieldFlower" => (255,240,0,"gold"),
            "FieldGold" or "FieldShell" when amount.StartsWith('-') => (229,0,0,"red"),
            "FieldGold" or "FieldShell" => (255,240,0,"gold"),
            "HudMole" when amount.StartsWith('-') => (255,0,0,"red"),
            "HudMole" => (255,127,0,"orange"),
            _ => throw new InvalidDataException(icon)
        };
        var image=art.Picture(icon);
        var numbers=art.Picture("HudNumbers");
        var stamps=new int[numbers.Width*numbers.Height];
        Render.GraphicsDriver.GetImageData(numbers,stamps);
        int x0=(int)MathF.Round(anchor.X), y0=(int)MathF.Round(anchor.Y);
        int tested=0, best=0, displacement=0;
        // The screen effect uses render time. Find the vertical rise from this transaction's frame.
        for(int rise=0; rise<=(verify ? 20 : 90); rise++)
        {
            int hits=0;
            tested=0;
            for (int i=0; i<amount.Length; i++)
            {
                int glyph=amount[i]-32, sx=glyph%16*16, sy=glyph/16*20;
                for (int y=0; y<20; y++)
                for (int x=0; x<16; x++)
                {
                    int sample=stamps[(sy+y)*numbers.Width+sx+x], white=sample&255;
                    if ((uint)sample>>24!=255 || white<170) continue;
                    int index=(y0-rise-(image.Height+20)/2+y)*Width+x0+20+i*16+x;
                    int observed=frame[index];
                    int r=white*red/255,g=(sample>>8&255)*green/255,b=(sample>>16&255)*blue/255;
                    if (shade is {} s)
                    {
                        r=Math.Min(255,2*r*s.R/255);
                        g=Math.Min(255,2*g*s.G/255);
                        b=Math.Min(255,2*b*s.B/255);
                    }
                    int tolerance=shade.HasValue ? 12 : 39;
                    bool matches=IsImageColor(observed,r|(g<<8)|(b<<16),tolerance);
                    tested++;
                    if(matches) hits++;
                }
            }
            if(hits>best) { best=hits; displacement=rise; }
        }
        int iconX=x0-image.Width/2, iconY=y0-displacement-image.Height;
        if (verify)
        {
            if (absent)
            {
                Require(tested > 25 && best <= tested * .22, $"{icon} {tint} {amount} must not replay: {best}/{tested} glyph samples");
                Console.WriteLine($"{icon} {tint} {amount} absent: {best}/{tested} glyph samples.");
                return;
            }
            Require(tested>25 && best>=tested*.8,$"{amount} original {tint} digit mask: {best}/{tested}");
            if (shade.HasValue)
                MatchMapArt(art,frame,new(icon,new(0,0,image.Width,image.Height)),new(iconX,iconY,image.Width,image.Height),shade,icon);
            else MatchScreenArt(frame,icon,iconX,iconY,45);
            Console.WriteLine($"{icon} and {tint} {amount} bitmap: {best}/{tested} glyph samples.");
        }
        if (foreground == null || best == 0) return;
        // Only nontransparent source pixels in the later HUD layer can cover the worker.
        var iconPixels=new int[image.Width*image.Height];
        Render.GraphicsDriver.GetImageData(image,iconPixels);
        for(int y=0;y<image.Height;y++)
        for(int x=0;x<image.Width;x++)
            if((uint)iconPixels[y*image.Width+x]>>24!=0) foreground.Add((iconY+y)*Width+iconX+x);
        int glyphTop=y0-displacement-(image.Height+20)/2;
        for(int i=0;i<amount.Length;i++)
        {
            int glyph=amount[i]-32, sx=glyph%16*16, sy=glyph/16*20;
            for(int y=0;y<20;y++)
            for(int x=0;x<16;x++)
                if((uint)stamps[(sy+y)*numbers.Width+sx+x]>>24!=0)
                    foreground.Add((glyphTop+y)*Width+x0+20+i*16+x);
        }
    }
}
