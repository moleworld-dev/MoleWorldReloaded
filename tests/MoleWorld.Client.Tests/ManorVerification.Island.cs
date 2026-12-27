using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private void OpenIslandLedgerFromStore()
    {
        Tap(new(945,718));
        Require(ActiveIslandView?.InIslandStore == true, "Build hammer opens the shared island store.");
        Tap(new(292,44));
    }

    private IEnumerable<bool> VerifyIsland(string session)
    {
        IslandSave ReadIsland() => ReadAccountIsland();
        InputPoint Pixel(float x, float y)
        {
            return new(Viewport.Transform.LogicalToPixels(x, y));
        }
        void Travel()
        {
            Key((KeyCode)'T');
            Tap(new(96,433));
            if (Game.Level>=18) Tap(new(447,464));
        }
        if (session is "island-bran" or "island-bran-reload")
        {
            foreach (bool frame in VerifyBranTutorial(session == "island-bran-reload", Travel)) yield return frame;
            yield break;
        }
        if (session == "island-viewport")
        {
            foreach (bool frame in VerifyIslandViewport(Travel)) yield return frame;
            yield break;
        }
        if (session is "island-shell-tree" or "island-shell-tree-reload")
        {
            foreach (bool frame in VerifyIslandShellTree(session == "island-shell-tree-reload", Travel)) yield return frame;
            yield break;
        }
        if(session.StartsWith("island-edit",StringComparison.Ordinal))
        {
            foreach(var frame in VerifyIslandEditing(session=="island-edit-reload",Travel)) yield return frame;
            yield break;
        }
        if (session is "island-balloon-arch" or "island-balloon-arch-reload" or "island-balloon-arch-finished")
        {
            foreach (var frame in VerifyIslandBalloonArch(session, Travel)) yield return frame;
            yield break;
        }
        if (session is "island-decor-output" or "island-decor-output-reload" or "island-decor-output-warehouse")
        {
            foreach (bool frame in VerifyIslandDecorOutput(session, Travel)) yield return frame;
            yield break;
        }
        if (session is "island-catalog" or "island-catalog-reload")
        {
            foreach (bool frame in VerifyIslandCatalog(session == "island-catalog-reload", Travel)) yield return frame;
            yield break;
        }
        if (session == "island-level-up")
        {
            foreach (bool frame in VerifyIslandLevelUp(Travel)) yield return frame;
            yield break;
        }
        if (session == "island-night")
        {
            foreach (bool frame in VerifyIslandNight(Travel)) yield return frame;
            yield break;
        }
        if (session.StartsWith("island-expansion",StringComparison.Ordinal))
        {
            foreach(var frame in VerifyIslandExpansion(session,Travel)) yield return frame;
            yield break;
        }
        if (session is "island-restaurant" or "island-restaurant-reload" or "island-restaurant-max")
        {
            foreach(var frame in VerifyIslandRestaurant(session,Travel)) yield return frame;
            yield break;
        }
        if (session.StartsWith("island-online", StringComparison.Ordinal))
        {
            foreach (var frame in VerifyIslandOnline(session, Travel)) yield return frame;
            yield break;
        }
        if (session is "island-staff-low" or "island-staff-five")
        {
            foreach (var frame in VerifyIslandStaffPrompts(session == "island-staff-low", Travel)) yield return frame;
            yield break;
        }
        if (session == "island-daily-work")
        {
            foreach (var frame in VerifyIslandDailyWork(Travel)) yield return frame;
            yield break;
        }
        if (session == "island-shop-shortages")
        {
            foreach (var frame in VerifyIslandShopShortages(Travel)) yield return frame;
            yield break;
        }
        if (session is "island-shops" or "island-shops-reload")
        {
            foreach(var frame in VerifyIslandShops(session=="island-shops-reload",Travel)) yield return frame;
            yield break;
        }
        if (session is "island-story" or "island-story-reload")
        {
            foreach (var frame in VerifyIslandStory(session == "island-story-reload", Travel)) yield return frame;
            yield break;
        }
        if (session is "island-apartment" or "island-apartment-reload")
        {
            foreach (var frame in VerifyIslandApartment(session == "island-apartment-reload", Travel)) yield return frame;
            yield break;
        }
        if (session is "island-cafe" or "island-cafe-reload" or "island-cafe-legacy")
        {
            foreach (var frame in VerifyIslandCafe(session,Travel)) yield return frame;
            yield break;
        }
        if (session is "island-ship" or "island-ship-reload" or "island-late")
        {
            foreach (var frame in VerifyWestDock(session,Travel)) yield return frame;
            yield break;
        }
        if (session=="island-reload")
        {
            var receipt = File.ReadAllLines(Path.Combine(runRoot, "first-island-wallet.txt")).Select(int.Parse).ToArray();
            Require(Game.Level == receipt[0], "The shared manor level survived restart.");
            var before = ReadIsland();
            Require(before.HasCollected && before.Coins == receipt[1] && before.Experience == receipt[2] && before.Potatoes == receipt[3], "Missing first-process VIP3 island harvest.");
            Require(before.Hiring==1 && before.HireReady>0,"Apartment hiring queue was lost across processes.");
            Travel();
            yield return true;
            Require(!InManor && ReadIsland().HouseReady == before.HouseReady,"Island did not open with the stored timer.");
            // The player remains at the house. Tap the building a second time, using its
            // source footprint/position and the island's original first-expansion camera.
            var point = before.Position!.Value.Center;
            float cx = Math.Clamp(point.X-Width*.5f,1950,3540-Width);
            float cy = Math.Clamp(point.Y-Height*.53f,0,870-Height);
            Tap(new(2575-cx,255-cy));
            for (int i=0; i<18; i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
            yield return true;
            Capture("golden-island-reload");
            if(ActiveIslandView?.InRestaurant==true)Key(KeyCode.Escape);
            Tap(new(79,717));
            yield return true;
            Require(ActiveIslandView == null && !InManor, "The owner saves the island and opens the main friend directory");
            MatchScreenArt(Capture("island-friends"),"FriendsRecommend",60,446,5);
            Tap(new(66,720));
            var again = ReadIsland();
            Require(InManor && again.Coins == before.Coins && again.Experience == before.Experience &&
                again.HouseReady == before.HouseReady,"Harvest paid twice after process restart.");
            Console.WriteLine("D3D11 Golden Island: saved home, position, balance and 12-hour cooldown survived a separate process.");
            yield break;
        }
        Require(Game.Level < 18 && ReadIslandEstate().GoldenIslandSave == null,"Expected a fresh island profile.");
        Travel();
        yield return true;
        Require(!InManor && ReadIslandEstate().GoldenIslandSave == null,"Travel from a low-level village bypassed the island gate.");
        MatchScreenArt(Capture("golden-island-level-gate"),"TravelMessage",309,240,8);
        Tap(new(520,464));
        Key(KeyCode.Escape);
        Require(InManor,"Could not dismiss travel notice.");
        int required = Enumerable.Range(0,1_000_000).First(x => ManorCatalog.Default.LevelAt(x)==18);
        Require(Game.BeginFishing() && Game.CompleteFishing(1,required-Game.Experience) && Game.Level==18,"Level 18 test fixture.");

        // The west bank opens only after constructing its crossing.
        const int leftBridge = 15002;
        Game.ApplyIslandAccountChange(1000, 0, 0);
        var crossing = Game.SuggestedCrossing(leftBridge) ?? throw new InvalidDataException("Missing west-bank bridge site.");
        Require(Game.SelectConstruction(leftBridge), "The level-18 fixture unlocks the original west-bank bridge.");
        Require(Game.PlaceConstruction(crossing.Site, CurrentTime, crossing.Flipped),
            $"Build the west-bank crossing at {crossing.Site}. {Game.Status}");
        shopTestTime = shopTestTime.AddDays(5).AddSeconds(1);
        base.OnUpdate(TimeSpan.Zero);
        Require(Game.GetLand(crossing.Site) == LandStage.Ready, "The finished bridge opens the west shore.");
        yield return true;
        Require(InManor && DisplayedManorLevel == null, "Finish the level prompts before panning to the plane.");
        var planeTile = new Tile(2, 15);
        PanManorTo(planeTile, new(110, 420));
        var plane = ToScreen(planeTile);
        Require(plane.X is > 0 and < Width && plane.Y is > 80 and < 680,"The plane did not scroll into view.");
        Tap(plane);
        yield return true;
        MatchScreenArt(Capture("travel-flight-confirm"),"TravelCancel",551,438,8);
        Tap(new(610,463));
        Require(InManor && ReadIslandEstate().GoldenIslandSave==null,"Cancelling the flight must keep the same manor and save");
        int openingBeans = Game.Coins, openingXp = Game.Experience;
        var mainlandMedals = ManorAchievements.All.Where(m => Game.AchievementUnlocked(m.Id)).Select(m => m.Id).ToHashSet();
        Tap(plane);
        Tap(new(447,464));
        FinishIslandStory(1);
        yield return true;
        var arrival = ReadIsland();
        var newMainlandMedals = ManorAchievements.All.Where(m => !mainlandMedals.Contains(m.Id) && Game.AchievementUnlocked(m.Id)).ToArray();
        Require(!InManor && arrival.Coins == openingBeans + 61_000 + newMainlandMedals.Sum(m => m.Gold) &&
            arrival.Experience == openingXp + 60_500 + newMainlandMedals.Sum(m => m.Experience),
            $"First flight wallet {openingBeans}/{openingXp} -> {arrival.Coins}/{arrival.Experience}, with mainland medals [{string.Join(',', newMainlandMedals.Select(m => m.Id))}].");
        var islandArrival = Capture("golden-island");
        var landing = ReadIsland().Position!.Value;
        VerifyIslandActor(islandArrival, landing.Center);
        MatchScreenArt(islandArrival,"HudBuild",880,664,10);
        MatchScreenArt(islandArrival,"HudFriends",15,664,10);
        int selectedAvatar = AvatarId;
        void TouchIslandControl(Rect area)
        {
            var p = new InputPoint(Viewport.Transform.LogicalToPixels((area.X + area.Width / 2), (area.Y + area.Height / 2)));
            Input.Dispatch(InputEvent.Touch(new(9, p, p, false, InputTouchState.Pressed)));
            Input.Dispatch(InputEvent.Touch(new(9, p, p, true, InputTouchState.Released)));
        }
        TouchIslandControl(ManorHud.BoardPortrait);
        yield return true;
        var afterPortrait = Capture("golden-island-portrait");
        VerifyIslandActor(afterPortrait, landing.Center);
        Require(AvatarId == selectedAvatar && ReadIsland().Position == landing,
            "the island portrait consumes touch without starting a walk or changing the avatar");
        TouchIslandControl(ManorHud.UserBoardHandle(false));
        yield return true;
        var handle = ManorHud.UserBoardHandle(true);
        MatchScreenArt(Capture("golden-island-board-fold"), "HomeFold", handle.X, handle.Y, 8);
        TouchIslandControl(handle);
        yield return true;
        var reopened = ReadFrame();
        var portrait = ManorHud.BoardPortrait;
        for (int y = portrait.Y; y < portrait.Y + portrait.Height; y++)
            for (int x = portrait.X; x < portrait.X + portrait.Width; x++)
                Require(reopened[y * Width + x] == islandArrival[y * Width + x], "expanded island portrait restored its pixels");
        // The default roster is generated on entering the island. Tap the visible
        // wandering local. Her greeting consumes the tap and the player stays put.
        var greetingPoint = ActiveIslandView!.IslandResidentTouchPoint(104);
        Require(ActiveIslandView.IslandNpcPrompt(104) == null, "Oscar has no recycling prompt on a new island without goods");
        Tap(greetingPoint);
        for (int i=0; i<10; i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
        yield return true;
        var wandering = Capture("golden-island-residents");
        Require(ReadIsland().Position == landing,"The resident click instead moved the player.");
        int different = 0;
        for (int y=Math.Max(0,(int)greetingPoint.Y-64); y<Math.Min(Height,(int)greetingPoint.Y+64); y+=2)
            for (int x=Math.Max(0,(int)greetingPoint.X-50); x<Math.Min(Width,(int)greetingPoint.X+50); x+=2)
                if (islandArrival[y*Width+x] != wandering[y*Width+x]) different++;
        Require(different>75,"Island residents stayed frozen.");
        // Source 30002 is centered at (2580,240); spawn camera starts at (2008,88).
        var houseFlag=ActiveIslandView.HouseFlagBounds();
        Tap(new(houseFlag.X+houseFlag.Width/2,houseFlag.Y+houseFlag.Height/2));
        for (int i=0; i<30; i++) base.OnUpdate(TimeSpan.FromSeconds(.25));
        Require(ActiveIslandView.InBranQuest && ReadIsland().PendingBranReward == 1, "House receipt before story.");
        Tap(new(893, 703));
        FinishIslandStory(2);
        yield return true;
        var harvest = ReadIsland();
        Require(harvest.HasCollected && harvest.Coins==arrival.Coins+1080 && harvest.Experience==arrival.Experience+2160+600 && harvest.HouseReady>0,
            "Clicking Bu Lan's house did not grant the level-1 income and quest.");
        File.WriteAllLines(Path.Combine(runRoot, "first-island-wallet.txt"),
            new[] { Game.Level, harvest.Coins, harvest.Experience, harvest.Potatoes }.Select(n => n.ToString()));
        Capture("golden-island-harvest");
        OpenIslandLedgerFromStore();
        yield return true;
        Capture("golden-island-ledger");
        Tap(new(177,320));
        Require(ReadIsland().Hiring==1 && ReadIsland().HireReady>0,"Apartment sign-up did not enter the real six-hour queue.");
        Tap(new(350,199));
        yield return true;
        Capture("golden-island-blueprints");
        Tap(new(542,199));
        yield return true;
        Capture("golden-island-store");
        Tap(new(172,486));
        Require(ReadIsland().MelonReady==0,"Store accepted a sale without an available worker.");
        Tap(new(858,128));
        // Pan to the northeast limit and board the source return-plane sprite itself.
        Input.Dispatch(InputEvent.Mouse(new(Pixel(850,240),InputButtonState.Pressed,InputButtonState.Released,0)));
        Input.Dispatch(InputEvent.Mouse(new(Pixel(120,620),InputButtonState.Pressed,InputButtonState.Released,0)));
        Input.Dispatch(InputEvent.Mouse(new(Pixel(120,620),InputButtonState.Released,InputButtonState.Released,0)));
        yield return true;
        var offsets = new HashSet<int>();
        offsets.Add(VerifyReturnPlane(Capture("travel-island-return-plane")));
        for (int i=0; i<3; i++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(.21));
            yield return true;
            var screen = new int[Width*Height];
            Render.GraphicsDriver.GetImageData(FrameImage,screen);
            offsets.Add(VerifyReturnPlane(screen));
        }
        Require(offsets.Count>1,"The return plane did not bob on its source animation.");
        Require(HoldingPicture("GoldenIslandTerrain"), "The owner map holds the visible patches.");
        Tap(new(815,372));
        Require(InManor,"Return flight did not restore the main village.");
        yield return true;
        Require(!HoldingPicture("GoldenIslandTerrain"), "The return flight releases the terrain before another visit.");
        Travel();
        yield return true;
        Require(!InManor && ReadIsland().Position == harvest.Position,"Fast travel did not restore the island position.");
        Key(KeyCode.Escape);
        Require(InManor,"Keyboard return from the island failed.");
        Console.WriteLine("D3D11 Golden Island: level gate, main-village floatplane, island harvest, round trip and travel menu passed.");
    }

    private int VerifyReturnPlane(int[] screen)
    {
        // All nine plane poses share the fuselage. Its authored y goes from -97 to -90.
        using var texture = Resources.Get<Image>(new("mole","GoldenIslandPlane")).Load();
        var plane = texture.Value;
        var rgba = new int[plane.Width*plane.Height];
        Render.GraphicsDriver.GetImageData(plane,rgba);
        int hits = 0, chosen = 0, sampled = 0;
        for (int offset=0; offset<=7; offset++)
        {
            int correct = 0;
            sampled = 0;
            for (int y=3;y<plane.Height-15;y+=3)
            for (int x=3;x<plane.Width-3;x+=3)
            {
                int expected=rgba[y*plane.Width+x];
                if ((uint)expected>>24!=255) continue;
                int actual=screen[(301+offset+y)*Width+722+x];
                sampled++;
                bool same=true;
                for (int c=0;c<24;c+=8)
                    same &= Math.Abs((actual>>c&255)-(expected>>c&255))<=12;
                if (same) correct++;
            }
            if (correct>hits) { hits = correct; chosen = offset; }
        }
        Require(sampled>900 && hits>sampled*.9,$"Original return plane did not match its animated poses: {hits}/{sampled}.");
        return chosen;
    }

    private void VerifyIslandActor(int[] screen, Vector2 world)
    {
        // ID 102 front idle uses module 0, at (693,74) in the original island atlas.
        using var resource = Resources.Get<Image>(new("mole","Actor_island_mole")).Load();
        var atlas = resource.Value;
        var pixels = new int[atlas.Width * atlas.Height];
        Render.GraphicsDriver.GetImageData(atlas,pixels);
        int left = (int)MathF.Round(world.X-Math.Clamp(world.X-Width*.5f,1950,3540-Width))-17;
        int top = (int)MathF.Round(world.Y-Math.Clamp(world.Y-Height*.53f,0,870-Height))-63;
        int compared = 0, matched = 0;
        for (int y=1; y<72; y+=3)
        for (int x=1; x<39; x+=3)
        {
            int expected = pixels[(74+y)*atlas.Width+693+x];
            if ((uint)expected >> 24 != 255) continue;
            int actual = screen[(top+y)*Width+left+x];
            compared++;
            bool close = true;
            for (int channel=0; channel<24; channel+=8)
                close &= Math.Abs(((actual >> channel) & 255) - ((expected >> channel) & 255)) <= 9;
            if (close) matched++;
        }
        Require(compared >= 175 && matched*100 >= compared*82,
            $"Expected the original island hat and flowered shirt at the landing point, matched {matched}/{compared} pixels.");
    }
}
