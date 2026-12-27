using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Reflection;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Mining;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool ManorPromptsSession { get; init; }

    private IEnumerable<bool> VerifyManorPrompts()
    {
        const int rackId = 14127, koalaId = 14196;
        Tile mine = new(94, 9), rack = new(86, 15), koala = new(84, 12);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        testTime = testTime.AddHours(-3);
        var fixture = FarmGame.CreateEstate(scene.Map, testTime,
            [new(mine, FarmGame.MineId, 0, 4, 0), new(rack, rackId, 0, 4, 0), new(koala, koalaId, 0, 4, 0)]);
        var experience = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
        experience.SetValue(fixture, 362000);
        typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(fixture, 33);
        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        experience.SetValue(fixture, 362000);
        var collectionTimes = (Dictionary<Tile, long>)typeof(FarmGame).GetField("ranchCollection",
            BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fixture)!;
        collectionTimes[rack] = testTime.AddDays(-1).ToUnixTimeMilliseconds();
        collectionTimes[koala] = testTime.AddDays(-1).ToUnixTimeMilliseconds();
        Storage!.UserData.Write("manor/home.bin", fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));

        EnterWithPrimaryTouch(); yield return true;
        Require(InManor && Game.ActiveQuestId == 33 && Game.IsProductionReady(rack, CurrentTime) &&
            !Game.IsProductionReady(mine, CurrentTime) && IsArcadeFlagVisible(mine, CurrentTime),
            "the fixture opens into the manor with a ready output rack, a ready mine game and Puti's ongoing quest");

        Vector2 Foot(Tile site) => ToScreen(site) + scene.BedFoot(site) - scene.Center(site);
        Vector2 Camera() => scene.Center(scene.Map.Spawn) - ToScreen(scene.Map.Spawn);
        Vector2 Center(Rect box) => new(box.X + box.Width * .5f, box.Y + box.Height * .5f);

        using var poseAtlas = JsonDocument.Parse(art.Data("Actor_puti_data"));
        Rect PutiFrame((Vector2 Foot, int Action, double Elapsed, bool Flip) pose)
        {
            var data = poseAtlas.RootElement;
            var action = data.GetProperty("actions")[pose.Action].EnumerateArray().ToArray();
            int nativeTick = (int)Math.Floor(pose.Elapsed * data.GetProperty("tickRate").GetInt32()) %
                action.Sum(key => key[1].GetInt32());
            var current = action.First(key => (nativeTick -= key[1].GetInt32()) < 0);
            var ground = data.GetProperty("grounds")[pose.Action];
            var parts = data.GetProperty("frames")[current[0].GetInt32()].EnumerateArray().ToArray();
            var modules = data.GetProperty("modules");
            int keyFlags = current[4].GetInt32();
            int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
            foreach (var part in parts)
            {
                var module = modules[part[0].GetInt32()];
                int w = module[2].GetInt32(), h = module[3].GetInt32();
                int x = part[1].GetInt32(), y = part[2].GetInt32();
                if ((keyFlags & 1) != 0) x = -x - w;
                if ((keyFlags & 2) != 0) y = -y - h;
                bool rotated = ((keyFlags ^ part[3].GetInt32()) & 4) != 0;
                if (rotated) (w, h) = (h, w);
                x += current[2].GetInt32() - ground[0].GetInt32();
                y += current[3].GetInt32() - ground[1].GetInt32();
                if (pose.Flip) x = -x - w;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + w);
                bottom = Math.Max(bottom, y + h);
            }
            return new(left, top, right - left, bottom - top);
        }

        Vector2 CheckPuti(int[] frame)
        {
            var pose = PutiActorPose ?? throw new InvalidOperationException("Puti actor missing.");
            Rect sprite = PutiFrame(pose);
            Vector2 screenFoot = pose.Foot - Camera();
            // IPA npcalarm.png is 46×46. NpcPrompt anchors it at sprite-local (20,75),
            // scale 0.8, with a three-pixel vertical bob. The window rounds the drawn rectangle.
            Vector2 bottomAnchor = screenFoot + new Vector2(sprite.X + 20, sprite.Y + sprite.Height - 75);
            MatchPrompt(frame, "HudQuest", bottomAnchor, 37, 3, "Puti exclamation");
            return screenFoot + new Vector2(sprite.X + sprite.Width * .5f, sprite.Y + sprite.Height * .3f);
        }

        void CheckBuildings(int[] frame)
        {
            Rect activity = ArcadeFlagAt(mine);
            Vector2 mineFoot = Foot(mine);
            var mineArt = art.Catalog.World(FarmGame.MineId)!.Value.Source;
            // Original GameRoomFlag frame finishalarm.png is 79×82, placed above
            // a .68 body-height offset, with at most 35 points of rise.
            float expectedMineCenter = mineFoot.X + mineArt.Width / 18f;
            float restingMineBottom = mineFoot.Y - .68f * mineArt.Height;
            Require(activity is { Width: 79, Height: 82 } && Math.Abs(Center(activity).X - expectedMineCenter) <= 1 &&
                activity.Y + 82 >= restingMineBottom - 36 && activity.Y + 82 <= restingMineBottom + 1,
                $"mine activity flag in its original envelope: {activity}");
            int mineIconY = activity.Y + (int)MathF.Round(.4f * 82 - art.Picture("MiningGameIcon").Height * .5f);
            var icon = art.Picture("MiningGameIcon");
            Require(icon.Width == 56 && icon.Height == 52, "the retail iPad game_icon_3.png is 56×52");
            MatchScreenArt(frame, "MiningGameIcon", activity.X + (int)MathF.Round((79 - icon.Width) * .5f), mineIconY, 8);

            var decorationFoot = Foot(rack);
            // Object-target NpcPrompt places the 33×33 XP image above the 75×107 raster's
            // midpoint. The unflipped rack's own foot is at one quarter of its width.
            var rackAnchor = decorationFoot + new Vector2(75 / 4f, -107 - 15);
            MatchPrompt(frame, "HudExperience", rackAnchor, 33, 3, "rack production icon");

            // The iPad first module of share_02_scene_asprite action 3 is 86 pixels high.
            // NpcPrompt also moves the koala's icon 16 points left of that node's origin.
            var koalaAnchor = Foot(koala) + new Vector2(-16, -86 - 15);
            MatchPrompt(frame, "HudExperience", koalaAnchor, 33, 3, "koala production icon");
        }

        PanManorTo(mine, new(725, 300)); yield return true;
        int[] initial = Capture("01-original-prompts");
        Vector2 initialPuti = CheckPuti(initial);
        CheckBuildings(initial);
        Vector2 cameraBeforeGroundTap = Camera();
        var clearGround = (from x in Enumerable.Range(0, Game.Map.Width)
                           from y in Enumerable.Range(0, Game.Map.Height)
                           let site = new Tile(x, y)
                           let p = ToScreen(site)
                           where p.X is > 120 and < 780 && p.Y is > 225 and < 650 &&
                               !Game.IsWalkBlocked(site) && Game.GetStructureId(site) == 0 && Vector2.Distance(p, initialPuti) > 125 &&
                               Vector2.Distance(p, Foot(mine)) > 170 && Vector2.Distance(p, Foot(rack)) > 140 &&
                               Vector2.Distance(p, Foot(koala)) > 140
                           orderby Vector2.DistanceSquared(p, new Vector2(345, 510))
                           select p).First();
        Tap(clearGround);
        base.OnUpdate(TimeSpan.FromSeconds(.32)); yield return true;
        Require(InManor && Camera() == cameraBeforeGroundTap,
            "empty ground no longer directs a player character or shifts the camera");
        Vector2 oldRackFlag = Center(ProductionFlagAt(rack)), oldMineFlag = Center(ArcadeFlagAt(mine));
        PanManorTo(mine, ToScreen(mine) - new Vector2(125, 23)); yield return true;
        Require(Vector2.Distance(oldRackFlag, Center(ProductionFlagAt(rack))) > 80 &&
            Vector2.Distance(oldMineFlag, Center(ArcadeFlagAt(mine))) > 80, "pointer drag moves the actual camera while the objects stay put");

        int[] panned = Capture("02-prompts-after-pan");
        Vector2 puti = CheckPuti(panned);
        CheckBuildings(panned);
        Vector2 pannedCamera = Camera();
        Tap(puti); yield return true;
        Require(InMainQuestDialog && Game.ActiveQuestId == 33 && Camera() == pannedCamera,
            "the panned Puti actor opens the quest without a trip to his old screen position");
        Capture("03-puti-quest-from-panned-actor");
        Key(KeyCode.Escape); yield return true;
        int coins = Game.Coins;
        Tap(Center(ProductionFlagAt(rack)));
        Require(Game.Coins == coins + 16 && !Game.IsProductionReady(rack, CurrentTime) &&
            Camera() == pannedCamera, "clicking the panned rack icon immediately pays its 16 beans");
        yield return true; Capture("04-rack-output-from-panned-icon");
        Tap(Center(ProductionFlagAt(koala))); yield return true;
        Require(!Game.IsProductionReady(koala, CurrentTime), "the corrected koala prompt collects its output");

        var wideMine = (from x in Enumerable.Range(99, 6)
                        from y in Enumerable.Range(7, 9)
                        let tile = new Tile(x, y)
                        where Game.CanPreviewPlacement(mine, tile, FarmGame.MineId, false, false)
                        orderby Math.Abs(103 - x) + Math.Abs(10 - y)
                        select tile).First();
        Require(Game.MoveStructure(mine, wideMine, CurrentTime), "move the test mine near the east edge of the unlocked manor");
        mine = wideMine;
        foreach (bool frame in ResizeWidescreenClient(WideWindowWidth)) yield return frame;
        void Mouse(float x, InputButtonState state) => Input.Dispatch(InputEvent.Mouse(new(
            new(Viewport.Transform.LogicalToPixels(x, 480)),
            state, InputButtonState.Released, 0)));
        float dragTo = 500 + 1130 - ToScreen(mine).X;
        Mouse(500, InputButtonState.Pressed);
        Mouse(dragTo, InputButtonState.Pressed);
        Mouse(dragTo, InputButtonState.Released);
        yield return true;
        var activity = ArcadeFlagAt(mine);
        Require(activity.X > Width && activity.X + activity.Width < Viewport.Transform.PixelsToLogical(Viewport.PixelWidth, 0).X,
            $"the mine flag is fully inside the wide viewport wing: {activity}");
        int[] wideFrame = Capture("05-mine-activity-in-wide-wing", presented: true);
        int wideLeft = Viewport.EnclosingLogicalBounds.X;
        var miningIcon = art.Picture("MiningGameIcon");
        var iconPosition = new Vector2(activity.X + MathF.Round((activity.Width - miningIcon.Width) * .5f),
            activity.Y + MathF.Round(activity.Height * .4f - miningIcon.Height * .5f));
        MatchPrompt(wideFrame, "MiningGameIcon", iconPosition + new Vector2(miningIcon.Width * .5f - wideLeft, miningIcon.Height),
            miningIcon.Width, 0, "mine activity flag in the wide wing", PresentedFrameImage.Width, miningIcon.Height);
        var scaledWindow = CaptureWidescreenClient("06-mine-activity-window-1248x600");
        Require(scaledWindow.Width == 1248 && scaledWindow.Height == 600, "the flag is presented in the scaled Windows client");
        var wideCamera = Camera();
        Tap(Center(activity)); yield return true;
        var mining = WorkshopBoard<MiningGame>();
        Require(!mining.HasPlayed && Camera() == wideCamera, "the mine flag in the wide wing reaches its game selection");
        Capture("07-mine-activity-from-wide-flag", presented: true);
        Console.WriteLine("Main manor prompts: Puti, the rack and the koala match their iPad anchors after a pointer drag. The mine flag is visible and opens the game beyond the 4:3 frame in the 1248 x 600 window.");

        // Render the same authored pose on both sides of the iPad frame at the same game time.
        var crowd = new MoleWorld.Client.Residents.ResidentCrowd();
        var actor = art.Actor("mole");
        Rect wide = new(-288, 0, 1600, Height);
        using var wideTarget = Render.GraphicsDriver.CreateRenderTarget(wide.Width, wide.Height);
        var canvas = Render.CreateGraphics(wideTarget);
        canvas.Translate(-wide.X, 0);
        var pixels = new int[wide.Width * wide.Height];
        crowd.UpdateVisible(scene, fixture, 0, CurrentTime, art, scene.Beds, actor, null, false, true, false, _ => {}, (_, _) => {});
        long beforeDraws = fixture.Revision;
        foreach (Vector2 destination in new Vector2[] { new(-180, 400), new(1200, 400), new(600, Height + 88) })
        {
            crowd.BeginDraw();
            Vector2 camera = crowd.PutiActorPose!.Value.Foot - destination;
            canvas.Clear(Color.Black);
            crowd.DrawThrough(canvas, actor, camera, wide, float.PositiveInfinity);
            Render.GraphicsDriver.GetImageData(wideTarget, pixels);
            var center = crowd.PutiPromptWorld!.Value - camera - new Vector2(wide.X, 0);
            MatchPrompt(pixels, "HudQuest", center + new Vector2(0, 18.5f), 37, 0,
                $"Puti in wide manor at {destination}", wide.Width, minimumSamples: destination.Y > Height ? 20 : 50);
        }

        Require(fixture.Revision == beforeDraws, "A repeated draw cannot advance the village.");
        crowd.UpdateVisible(scene, fixture, .2, CurrentTime, art, scene.Beds, actor, null, false, true, false, _ => {}, (_, _) => {});
        Require(crowd.GreetPuti(crowd.PutiTouchWorld!.Value), "the visible Puti starts the greeting copy");
        var greeting = crowd.PutiActorPose!.Value;
        Rect greetingFrame = PutiFrame(greeting);
        float greetingBottom = greeting.Foot.Y + greetingFrame.Y + greetingFrame.Height - 75;
        Require(greeting.Action == 1 && Math.Abs(crowd.PutiPromptWorld!.Value.Y - (greetingBottom - .4f * 46)) < .01f,
            "the greeting copy restarts the independent original exclamation bob on its first frame");
        Console.WriteLine("Puti's greeting copy starts a new floating prompt at its current frame anchor.");

        HashSet<bool> testedFacings = [];
        for (int step = 1; step <= 400 && testedFacings.Count < 2; step++)
        {
            crowd.UpdateVisible(scene, fixture, .2 + step * .25, CurrentTime, art, scene.Beds, actor, null, false, true, false, _ => {}, (_, _) => {});
            var walkingPose = crowd.PutiActorPose!.Value;
            if (walkingPose.Action == 1 || walkingPose.Elapsed == 0 || !testedFacings.Add(walkingPose.Flip)) continue;
            Vector2 destination = new(550, 410);
            canvas.Clear(Color.Black);
            crowd.BeginDraw();
            crowd.DrawThrough(canvas, actor, walkingPose.Foot - destination, wide, float.PositiveInfinity);
            Render.GraphicsDriver.GetImageData(wideTarget, pixels);
            Rect frame = PutiFrame(walkingPose);
            var bottom = destination + new Vector2(frame.X + 20 - wide.X, frame.Y + frame.Height - 75);
            MatchPrompt(pixels, "HudQuest", bottom, 37, 3, $"Puti walking (mirror={walkingPose.Flip})", wide.Width);
        }
        Require(testedFacings.Count == 2, "both native walking orientations project the same local NPC prompt anchor");

        void MatchPrompt(int[] screen, string asset, Vector2 bottom, int width, int rise, string description, int stride = Width,
            int? markerHeight = null, int minimumSamples = 50)
        {
            int height = markerHeight ?? width;
            var icon = art.Picture(asset);
            using var target = Render.GraphicsDriver.CreateRenderTarget(width, height);
            var graphics = Render.CreateGraphics(target);
            graphics.Clear(new Color(0, 0, 0, 0));
            graphics.DrawImage(icon, 0, 0, width, height);
            int[] sample = new int[width * height];
            Render.GraphicsDriver.GetImageData(target, sample);
            int best = 0, total = 0;
            for (int offset = 0; offset <= rise; offset++)
            {
                total = 0;
                int x0 = (int)MathF.Round(bottom.X - width * .5f);
                int y0 = (int)MathF.Round(bottom.Y - height) - offset;
                int matches = 0;
                for (int y = 1; y < height - 1; y += 2)
                for (int x = 1; x < width - 1; x += 2)
                {
                    if (y0 + y < 0 || y0 + y >= screen.Length / stride || x0 + x < 0 || x0 + x >= stride) continue;
                    int expected = sample[y * width + x];
                    if ((uint)expected >> 24 < 253) continue;
                    total++;
                    if (IsImageColor(screen[(y0 + y) * stride + x0 + x], expected, 8)) matches++;
                }
                best = Math.Max(best, matches);
            }
            Require(total >= minimumSamples && best >= total * .8, $"{description}, original pixels around {bottom}: {best}/{total}");
            Console.WriteLine($"{description}: {best}/{total} original opaque pixels.");
        }
    }
}
