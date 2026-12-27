using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? ActivityCenterSession { get; init; }
    private IEnumerable<bool> VerifyActivityCenter(bool resume)
    {
        using var content = new ManorContent(Resources);
        string receipt = Path.Combine(runRoot,"activity-center-wallet.txt");
        void Touch(int x, int y)
        {
            var p = new InputPoint(Viewport.Transform.LogicalToPixels(x, y));
            Input.Dispatch(InputEvent.Touch(new(14,p,default,false,InputTouchState.Pressed)));
            Input.Dispatch(InputEvent.Touch(new(14,p,default,false,InputTouchState.Released)));
        }
        void Open()
        {
            if (InMainQuestDialog) Key(KeyCode.Escape);
            var board = ManorHud.UserBoardBounds;
            Require(InManor, "activity test starts each visit from the manor");
            Touch(board.X + 252, board.Y + 114);
            Require(ActivityLeaf == "Forecast", "native activity plaque opens the forecast");
        }
        void Right(string leaf) { Touch(978,384); Require(ActivityLeaf == leaf,"next activity is " + leaf); }
        void Left(string leaf) { Touch(35,384); Require(ActivityLeaf == leaf,"previous activity is " + leaf); }
        void Invitations() { Open(); Right("Seabed"); Right("Invitations"); }
        void Codes() { Right("Calendar"); Right("Bulletin"); Right("Codes"); }
        void Close() { Touch(987,35); Require(InManor,"activity center closes to home"); }
        void SignToday()
        {
            int stamps = Game.Footprints, shells = Game.BonusCurrency;
            Touch(271,525); Touch(271,525);
            Touch(978,384);
            Require(ActivityLeaf == "Calendar", "The success message blocks page turning.");
            Require(Game.IsDateSigned(Game.DailyDate.Day) && Game.Footprints == stamps + 1 && Game.BonusCurrency == shells,
                "two taps on today's calendar grant a single footprint and leave shells intact");
        }
        void Art(int[] frame,string id,int cx,int cy)
        {
            var image=content.Picture(id);
            MatchScreenArt(frame,id,cx-image.Width/2,cy-image.Height/2,9);
        }
        void WriteInvite(string text)
        {
            Touch(510,340);
            Require(NameWindow != 0 && UI.Services.TextInput is { Enabled: true },"native invitation field is focused");
            Require(UI.GetInputContext().TextInput is { KeyboardType: TextKeyboardType.Number,
                ReturnKeyType: TextReturnKeyType.Done, AutoCorrect: false, Suggestions: false },
                "Invitation entry uses a numeric keyboard and a Done key.");
            ReplaceName(text);
            Touch(433,435);
        }
        void WriteCode(string text)
        {
            Touch(513,482);
            Require(NameWindow != 0 && UI.Services.TextInput is { Enabled: true },"native event-code field is focused");
            Require(UI.GetInputContext().TextInput is { KeyboardType: TextKeyboardType.Text,
                ReturnKeyType: TextReturnKeyType.Done, AutoCapitalize: false, Suggestions: false },
                "Festival codes allow letters and digits without replacement.");
            ReplaceName(text);
            Touch(512,557);
        }
        string Balances() => string.Join(" ", Game.BonusCurrency, Game.Footprints, Game.StoredCount(FarmGame.FestivalGiftId),
            Game.LocalInviteShells, Game.HasClaimedLevelGift(5), Game.CouponCount(100014));
        if (ActivityCenterSession is "alice" or "alice-en" or "alice-hant" or "spring-poem" or "spring-poem-en" or "spring-poem-hant"
            or "green-rice" or "green-rice-en" or "green-rice-hant"
            or "lahm-spring" or "lahm-spring-en" or "lahm-spring-hant" or "kite" or "kite-en" or "kite-hant")
        {
            var scene = ManorScene.Load(content.Data("Manor_home"));
            var estate = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects.Select(o => o with { Crop = 0 }));
            SetFixtureBalance(estate, coins: 25_000, experience: 109_850, shells: 80);
            Storage.UserData.Write("manor/home.bin", estate.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));
        }
        EnterWithPrimaryTouch();
        // Draw and fixed updates may run at different rates when the estate opens.
        for (int i = 0; i < 6; ++i)
        {
            yield return true;
            if (InCampaign || InMainQuestDialog || InWiltWarning) { Key(KeyCode.Escape); continue; }
            if (InManor) break;
        }
        if (!InManor) Capture("activity-start-unexpected");
        Require(InManor,"home after the title and introductory story");

        if (ActivityCenterSession?.StartsWith("kite", StringComparison.Ordinal) == true)
        {
            Invitations(); Right("Calendar"); Right("Bulletin"); Touch(278, 394);
            Touch(978, 384); Key(KeyCode.Down);
            yield return true;
            Capture("kite-calendar");
            Touch(278, 264);
            yield return true;
            foreach (bool frame in VerifyKite(ActivityCenterSession == "kite-reload", Touch)) yield return frame;
            yield break;
        }
        if (ActivityCenterSession?.StartsWith("lahm-spring", StringComparison.Ordinal) == true)
        {
            Invitations(); Right("Calendar"); Right("Bulletin"); Touch(278, 394);
            Touch(978,384);
            yield return true;
            Capture("lahm-calendar");
            Touch(35,384); Touch(978,384); Touch(278,198);
            yield return true;
            foreach (bool frame in VerifyLahmSpring(ActivityCenterSession == "lahm-spring-reload", Touch)) yield return frame;
            yield break;
        }
        if (ActivityCenterSession?.StartsWith("green-rice", StringComparison.Ordinal) == true)
        {
            Invitations(); Right("Calendar"); Right("Bulletin"); Touch(278, 394);
            yield return true;
            Capture("rice-calendar");
            Touch(278, 588);
            yield return true;
            foreach (bool frame in VerifyGreenRice(ActivityCenterSession == "green-rice-reload", Touch)) yield return frame;
            yield break;
        }
        if (ActivityCenterSession?.StartsWith("spring-poem", StringComparison.Ordinal) == true)
        {
            Invitations(); Right("Calendar"); Right("Bulletin");
            Touch(278, 394); Touch(278, 459);
            yield return true;
            foreach (bool frame in VerifySpringPoem(ActivityCenterSession.EndsWith("-reload", StringComparison.Ordinal), Touch))
                yield return frame;
            yield break;
        }
        if (ActivityCenterSession is "alice" or "alice-reload" or "alice-en" or "alice-hant")
        {
            Invitations(); Right("Calendar"); Right("Bulletin");
            Touch(278, 394);
            yield return true;
            Capture("alice-calendar");
            Touch(278, 524);
            yield return true;
            foreach (bool frame in VerifyAlice(ActivityCenterSession == "alice-reload", Touch)) yield return frame;
            yield break;
        }
        if (ActivityCenterSession == "caribbean-return")
        {
            Invitations(); Right("Calendar"); Right("Bulletin");
            yield return true;
            Capture("01-activity-bulletin");
            Touch(277, 329);
            Require(Game.CaribbeanStarted && Game.CaribbeanReached == 0 && !InActivityCenter && !InManor, "the bulletin opens the voyage");
            yield return true;
            Capture("02-caribbean-from-bulletin");
            Touch(889, 101); yield return true;
            Require(ActivityLeaf == "Bulletin", "closing the Caribbean restores the same fifth activity page");
            MatchScreenArt(Capture("03-return-to-bulletin"), "QuestActivitySelected", 181, 180, 9);
            Right("Codes"); Left("Bulletin"); Close();

            Key(KeyCode.Tab); Key((KeyCode)'A'); Touch(277, 329);
            Require(!InManor && ActivityLeaf == null, "the task book opens the same chart");
            Touch(889, 101); yield return true;
            MatchScreenArt(Capture("04-return-to-task-bulletin"), "QuestActivitySelected", 181, 180, 9);
            Touch(987, 35); Require(InManor, "the task bulletin still closes to the manor");

            Key((KeyCode)'T'); Touch(614, 43); Touch(889, 101); yield return true;
            MatchScreenArt(Capture("05-return-to-travel"), "TitleClose", 945, 10, 9);
            Touch(978, 43); Require(InManor, "the travel map still closes to the manor");
            Console.WriteLine("Windows D3D11 Caribbean returns to its activity bulletin, task bulletin or travel map according to the real entry.");
            yield break;
        }
        if (ActivityCenterSession == "daily-sign")
        {
            Invitations(); Right("Calendar");
            yield return true;
            Capture("daily-sign-available");
            SignToday();
            yield return true;
            Capture("daily-sign-feedback");
            Touch(521, 480);
            yield return true;
            Capture("daily-sign-claimed");
            Close();
            Console.WriteLine("Daily sign-in passed through the activity calendar.");
            yield break;
        }
        if (resume)
        {
            Require(File.ReadAllText(receipt)==Balances() && Game.UsedSilkInvitation && Game.UsedFestivalCode &&
                Game.HasCollectedLocalInvite(0) && Game.HasVisitedNpcManor,"second Windows process restores each activity receipt");
            Invitations();
            Touch(744,432); Touch(600,599);
            yield return true;
            Capture("activity-center-reload-invites");
            Require(UI.Services.TextInput is { Enabled: false } && Game.LocalInviteShells==10,"claimed invitation cannot reopen collection or validation");
            Codes();
            WriteCode("MOLE550");
            yield return true;
            Capture("activity-center-reload-code");
            Right("Gifts"); Touch(263,564);
            Left("Codes"); Left("Bulletin"); Left("Calendar"); Touch(271,525);
            Require(File.ReadAllText(receipt)==Balances(),"calendar, level gift, invited player and festival code all reject repeats");
            Close();
            Console.WriteLine("PASS ActivityCenter reload. Invitation, recruited resident, festival decoration, daily stamp and level gift retain their balances.");
            yield break;
        }

        Require(Game.Level<5 && !Game.HasVisitedNpcManor && !Game.UsedFestivalCode,"fresh estate with no activity entitlements");
        Open();
        yield return true;
        var forecast=Capture("activity-center-forecast");
        using (var poster = Resources.Get<WindEngine.Graphics.Imaging.Image>(new("mole", "ActivityForecast")).Load())
            MatchScreenArt(forecast,"ActivityForecast",(Width-poster.Value.Width)/2,(Height-poster.Value.Height)/2,9);
        MatchScreenArt(forecast,"QuestClose",955,0,9);
        Right("Seabed"); Right("Invitations");
        yield return true;
        Art(Capture("activity-center-invitations-empty"),"InviteRulesButton",248,599);
        Touch(248,599);
        yield return true;
        Art(Capture("activity-center-invite-rules"),"InviteRulesTitle",512,234);
        Touch(978,384); Require(ActivityLeaf=="Invitations","modal captures page-turn touches");
        Touch(767,200); Touch(600,599);
        yield return true;
        Art(Capture("activity-center-invite-dialog"),"InviteCodeTitle",512,243);
        int freshWallet=Game.BonusCurrency;
        WriteInvite("55X");
        Require(UI.GetInputContext().TextInput?.HasError == true && Game.BonusCurrency == freshWallet,
            $"Malformed codes remain editable and cannot grant shells. Input {UI.Services.TextInput?.Enabled}, " +
            $"field {UI.GetInputContext().FocusedNode?.AccessibleName}, error {UI.GetInputContext().TextInput?.HasError}.");
        Key(KeyCode.Back);
        Require(UI.GetInputContext().TextInput?.Text == "55", "Backspace only edits the draft.");
        Key(KeyCode.Space);
        Require(UI.GetInputContext().TextInput != null, "Space while editing cannot submit the invitation.");
        yield return true;
        Capture("activity-invalid-invite");
        WriteInvite("550005");
        Require(Game.BonusCurrency==freshWallet && !Game.UsedSilkInvitation,"new estate cannot collect even with the correct code");
        Touch(573,435);
        Right("Calendar");
        yield return true;
        var calendar=Capture("activity-center-calendar");
        Art(calendar,"DailySignTitle",414,191);
        SignToday();
        Touch(521, 480);
        Right("Bulletin");
        yield return true;
        var bulletin=Capture("activity-center-bulletin");
        MatchScreenArt(bulletin,"QuestActivitySelected",181,180,9);
        Touch(275,523);
        yield return true;
        var notice=Capture("activity-center-bulletin-code");
        VerifyBulletinCode(notice,content);
        MatchScreenArt(notice,"QuestJoinActivity",660,526,9);
        Touch(741,550);
        Require(ActivityLeaf=="Codes","commemorative bulletin opens its own redemption form");
        Left("Bulletin"); Right("Codes");
        yield return true;
        var codePage=Capture("activity-center-codes");
        Art(codePage,"ActivityCodeTitle",512,182);
        Art(codePage,"ActivityCodeGet",512,557);
        int flowers=Game.StoredCount(FarmGame.FestivalGiftId);
        WriteCode("MOLE551");
        Require(Game.StoredCount(FarmGame.FestivalGiftId)==flowers && !Game.UsedFestivalCode,"invalid festival code preserves the warehouse");
        WriteCode("MOLE550"); WriteCode("MOLE550");
        Require(Game.UsedFestivalCode && Game.StoredCount(FarmGame.FestivalGiftId)==flowers+1 && Game.GetStoredStacks()
            .Any(s=>s.Id==FarmGame.FestivalGiftId && s.Count==flowers+1),"published code delivers one small flower bed to the real warehouse");
        yield return true;
        Capture("activity-center-code-redeemed");
        Right("Gifts");
        yield return true;
        Art(Capture("activity-center-gifts-locked"),"LevelGiftTitle",516,131);
        Touch(263,564); Require(!Game.HasClaimedLevelGift(5),"fresh estate sees the locked level-5 tier");
        string[] panels = ["ActivityForecast", "InviteBoard", "DailyCalendar", "ActivityCodeBoard", "LevelGiftBackground"];
        Require(panels.All(HoldingPicture), "The activity center reuses the visited panels during a visit.");
        Close();
        yield return true;
        Require(!panels.Any(HoldingPicture), "Closing the center releases the posters, calendar, codes and gift board.");

        // Prepare an eligible level-5 player using the normal completed-round reward calculation.
        Require(Game.BeginFishing() && Game.CompleteFishing(0,950-Game.Experience) && Game.Level==5,"eligible level-five fixture");
        for (int i=0;i<5;i++) { base.OnUpdate(TimeSpan.FromMilliseconds(20)); yield return true; }
        Invitations(); Codes(); Right("Gifts");
        int giftShells=Game.BonusCurrency, giftJade=Game.CouponCount(100014);
        Touch(263,564); Touch(263,564);
        Require(Game.HasClaimedLevelGift(5) && Game.BonusCurrency==giftShells+2 && Game.CouponCount(100014)==giftJade+10,
            "level-five gift now rewards all eligible claims once");
        yield return true;
        Capture("activity-center-gifts-claimed");
        Close();
        Require(Game.RecruitResident() && Game.LocalInviteCount==1,"eligible player has one newly recruited resident");
        Invitations();
        int allowance=Game.BonusCurrency;
        Touch(600,599); WriteInvite("550005");
        Require(!Game.UsedSilkInvitation && Game.BonusCurrency==allowance,"level five without a prior visit is insufficient");
        Touch(573,435); Close();
        Touch(81,710); Touch(585,512); Touch(182,466);
        yield return true;
        Capture("activity-center-visit-silt");
        Touch(68,718); Touch(68,718); Touch(68,718);
        Require(InManor && Game.HasVisitedNpcManor,"visit and leave Silk's archived estate through the friend village");
        Invitations();
        // Rewards from unrelated early medals can already have lifted this estate above five.
        // Keep its real NPC visit and recruit, and exercise both sides of the original minimum level.
        var experience=typeof(FarmGame).GetProperty(nameof(Game.Experience))!;
        experience.SetValue(Game,350);
        Require(Game.Level==4,"just below the invitation limit");
        Touch(600,599); WriteInvite("550005"); Touch(573,435); Touch(744,432);
        Require(!Game.UsedSilkInvitation && !Game.HasCollectedLocalInvite(0) && Game.BonusCurrency==allowance,
            "a visited, recruited level-four estate cannot collect either invite reward");
        experience.SetValue(Game,950);
        Require(Game.Level==5,"the minimum invitation level");
        allowance=Game.BonusCurrency;
        Touch(600,599);
        WriteInvite("550000"); WriteInvite("123456");
        Require(!Game.UsedSilkInvitation && Game.BonusCurrency==allowance,"self and unknown invitation codes pay nothing");
        WriteInvite("550005");
        Require(Game.UsedSilkInvitation && Game.BonusCurrency==allowance+10,"Silk's validated six-digit code pays ten shells");
        Touch(744,432); Touch(744,432);
        Require(Game.HasCollectedLocalInvite(0) && Game.LocalInviteShells==10 && Game.BonusCurrency==allowance+20,
            "the recruited resident pays exactly ten more");
        yield return true;
        Capture("activity-center-invitations-redeemed");
        Touch(599,432);
        yield return true;
        Require(!InActivityCenter && !InManor,"invite-list visit opens the local resident directory");
        MatchScreenArt(Capture("activity-center-visit-local-residents"),"QuestActivitySelected",181,245,9);
        Key(KeyCode.Escape);
        Require(InManor,"leaving the invited resident returns to the main estate");
        File.WriteAllText(receipt,Balances());
        Console.WriteLine("PASS ActivityCenter. Six original pages, commemorative bulletin, native Windows code input, level/visit gates, local resident visit, two ten-shell rewards and a warehoused decoration.");
    }

    private void VerifyBulletinCode(int[] actual,ManorContent content)
    {
        // Rasterise the announced string with the game's actual font, then match its solid ink on the page.
        using var hud = new ManorHud(Fonts,content);
        using var target = Render.GraphicsDriver.CreateRenderTarget(360,40);
        var g=Render.CreateGraphics(target);
        const int left=519,top=263;
        g.DrawImage(content.Picture("QuestBulletin"),new Rect(0,0,360,40),new Rect(left-80,top-75,360,40));
        var background=new int[360*40];
        Render.GraphicsDriver.GetImageData(target,background);
        hud.Text(g,"本期纪念码  MOLE550",0,0,IpadUi.QuestContentFontSize,ManorHud.Ink);
        var glyphs=new int[360*40];
        Render.GraphicsDriver.GetImageData(target,glyphs);
        int count=0,match=0;
        int codeStart=hud.TextWidth("本期纪念码  ",IpadUi.QuestContentFontSize);
        for(int y=0;y<40;y++)
            for(int x=codeStart;x<360;x++)
            {
                int expected=glyphs[y*360+x];
                if (Math.Abs((expected & 255) - (background[y*360+x] & 255)) < 65) continue;
                int pixel=actual[(top+y)*Width+left+x];
                count++;
                if (Math.Abs((pixel&255)-(expected&255))<=8 && Math.Abs(((pixel>>8)&255)-((expected>>8)&255))<=8) match++;
            }
        Require(count>100 && match>=count*.86,$"rendered bulletin contains the advertised MOLE550 code ({match}/{count} glyph pixels)");
    }
}
