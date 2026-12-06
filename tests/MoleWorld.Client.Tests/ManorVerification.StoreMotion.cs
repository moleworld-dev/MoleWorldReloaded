using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool StoreMotionSession { get; init; }
    internal bool StoreVillaOnly { get; init; }

    private void CheckStoreFlagAnimation(ManorContent art, int[] frame, int id)
    {
        // The first original module is 46px tall for both variants. StableAnimation (0xF8ACC)
        // truncates two thirds of its height before moving it down from the product card center.
        MatchActorFrame(art, frame, new(157.5f, 483.5f), "Scenery_obj_scene_data", "Scenery_obj_scene", [id == 14038 ? 13 : 14]);
    }

    private IEnumerable<bool> VerifyStoreMotion()
    {
        const int fountain = 14057, beehive = 14131, yellow = 14038, pink = 14039;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        Require(Storage!.UserData.Read("manor/home.bin") == null, "store animation needs an unused test directory");
        var estate = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects);
        var xp = typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!;
        xp.SetValue(estate, 964250);
        estate.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) estate.ReadAchievement(medal.Id);
        xp.SetValue(estate, 964250);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(estate, 6000);
        Storage.UserData.Write("manor/home.bin", estate.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(estate.Level));

        Tap(new(512, 686)); yield return true;
        if (StoreVillaOnly)
        {
            Require(InManor, "enter own manor before opening the villa shelf");
            foreach (bool frame in VerifyStoreVilla(art)) yield return frame;
            yield break;
        }
        Require(InManor && Game.Level == 24 && Game.CanSelectConstruction(beehive) && Game.CanSelectConstruction(fountain),
            "both examples are available through the normal shop");
        var cameraBeforeTap = ManorCameraReference();
        int beans = Game.Coins, experience = Game.Experience, shells = Game.BonusCurrency;
        void SelectFromShop(int id)
        {
            Tap(new(946, 711));
            SelectStoreItem(id);
        }
        void BackToShopMain()
        {
            Tap(new(963, 108));
            Tap(new(963, 108));
        }

        SelectFromShop(fountain); yield return true;
        int[] fountainStart = Capture("01-store-fountain");
        var body = art.Catalog.World(fountain)!.Value;
        MatchScreenArt(fountainStart, body.Id, 126, 468, 8, new Rect(body.Source.X, body.Source.Y + 36, 62, 17));
        // Native action 17 remaps to compact clip 15. The static base is anchored at (.5,.6)
        // in the original store and its water runs at the attached (31,-7) authored offset.
        Vector2 fountainOrigin = new(157.5f, 425.3f);
        MatchActorFrame(art, fountainStart, fountainOrigin, "Scenery_obj_scene_data", "Scenery_obj_scene", [15]);
        base.OnUpdate(TimeSpan.FromMilliseconds(290)); yield return true;
        int[] fountainLater = Capture("02-store-fountain-next-frame");
        MatchActorFrame(art, fountainLater, fountainOrigin, "Scenery_obj_scene_data", "Scenery_obj_scene", [15]);
        int fountainChanges = Changed(fountainStart, fountainLater, new(112, 396, 93, 76));
        Require(fountainChanges > 60, "the fountain water changes while the static pedestal retains its native position");

        BackToShopMain(); SelectStoreItem(beehive); yield return true;
        int[] hiveStart = Capture("03-store-beehive");
        // Native first module 74×122, not the 116×148 catalogue thumbnail. In the iPad
        // store the actor adds (25,5) at 0.8 scale after the 81px height-derived offset.
        Vector2 hiveOrigin = new(177.5f, 522.3f);
        MatchActorFrame(art, hiveStart, hiveOrigin, "Scenery_obj_scene_data", "Scenery_obj_scene", [25], scale: .8f);
        base.OnUpdate(TimeSpan.FromMilliseconds(440)); yield return true;
        int[] hiveLater = Capture("04-store-beehive-next-frame");
        MatchActorFrame(art, hiveLater, hiveOrigin, "Scenery_obj_scene_data", "Scenery_obj_scene", [25], scale: .8f);
        int hiveChanges = Changed(hiveStart, hiveLater, new(108, 414, 122, 119));
        Require(hiveChanges > 20, "the independently placed original beehive plays more than one frame");

        BackToShopMain(); SelectStoreItem(yellow); yield return true;
        CheckStoreFlagAnimation(art, Capture("05-store-yellow-flag-animation"), yellow);
        BackToShopMain(); SelectStoreItem(pink); yield return true;
        CheckStoreFlagAnimation(art, Capture("06-store-pink-flag-animation"), pink);
        Require(!InManor && !EditingObject && ManorCameraReference() == cameraBeforeTap && Game.Coins == beans && Game.Experience == experience &&
            Game.BonusCurrency == shells, "observing the original catalogue animations does not initiate a purchase");
        Console.WriteLine($"Store motion: fountain action 17 (compact 15), native origin {fountainOrigin}, {fountainChanges} changed pixels. " +
            $"Beehive 14131 origin {hiveOrigin}, scale 0.8, {hiveChanges} changed pixels. Both flag variants show retail animation.");
    }

    private IEnumerable<bool> VerifyStoreVilla(ManorContent art)
    {
        Tap(new(946, 711));
        SelectStoreItem(FarmGame.PrincessVillaId); yield return true;
        int[] first = Capture("01-princess-villa");

        // The 240×259 native body is fitted to a 207px card, with the original .9 scale and -14px Y offset.
        // Native NPC 94 action 3 is attached at 70% of the original body's width on its bottom edge.
        const float scale = .629305f;
        Vector2 origin = new(187.7066f, 537.2940f);
        var body = art.Catalog.World(FarmGame.PrincessVillaId)!.Value;
        Require(body.Source.Width == 240 && body.Source.Height == 259, "original villa body dimensions");
        using var bodyTarget = Render.GraphicsDriver.CreateRenderTarget(151, 163);
        body.Draw(Render.CreateGraphics(bodyTarget), art, new(0, 0, 151, 163));
        var bodyPixels = new int[151 * 163];
        Render.GraphicsDriver.GetImageData(bodyTarget, bodyPixels);
        int matches = 0, samples = 0;
        for (int y = 0; y < 100; y += 2)
        for (int x = 0; x < 151; x += 2)
        {
            int expected = bodyPixels[y * 151 + x];
            if ((uint)expected >> 24 != 255) continue;
            samples++;
            if (expected == first[(374 + y) * Width + 82 + x]) matches++;
        }
        Require(samples >= 100 && matches >= .95f * samples, $"villa body fits its original shop position ({matches}/{samples})");

        MatchActorFrame(art, first, origin, "Actor_princess_data", "Actor_princess", [3], scale: scale, moduleBottomLeft: true);
        base.OnUpdate(TimeSpan.FromMilliseconds(320)); yield return true;
        int[] later = Capture("02-princess-villa-next-frame");
        MatchActorFrame(art, later, origin, "Actor_princess_data", "Actor_princess", [3], scale: scale, moduleBottomLeft: true);
        int changes = Changed(first, later, new(164, 482, 50, 76));
        Require(changes > 30 && Changed(first, later, new(82, 374, 151, 100)) == 0,
            "princess animates in front of the unchanged villa");
        Console.WriteLine($"Store villa 6009: {matches}/{samples} original house samples, NPC 94 action 3 at {origin}, {changes} changed pixels.");
    }
}
