using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? AnimalCareSession { get; init; }

    private IEnumerable<bool> VerifyFriendAnimalCare(bool restart)
    {
        testTime = new(2026, 11, 27, 13, restart ? 1 : 0, 0, TimeSpan.FromHours(8));
        if (AnimalCareSession == "friend-quick-add")
        {
            // Reuse a copy of the first run; only the relationship is removed to expose the quick-add sign again.
            var original = ReadIslandEstate();
            Require(original.RemoveNeighborFriend("neighbor1"), "the copied estate already knows this neighbor");
            Storage.UserData.Write("manor/home.bin", original.Save());
            EnterWithPrimaryTouch(); yield return true;
            Tap(new(81,710)); Tap(new(201,515)); yield return true;
            foreach (bool frame in VerifyCareQuickAdd()) yield return frame;
            yield break;
        }
        const int cowA = 993, cowB = 994, cat = 975;
        string balancePath = Path.Combine(runRoot, "animal-care-start.txt");
        if (!restart)
        {
            using var fixtureContent = new ManorContent(Resources);
            var scene = ManorScene.Load(fixtureContent.Data("Manor_home"));
            var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
            SetFixtureBalance(fixture, experience: 267750);
            fixture.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
            SetFixtureBalance(fixture, experience: 267750);
            Storage!.UserData.Write("manor/home.bin", fixture.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(18));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.Level == 18, "enter the isolated visitor's own manor");
        int CouponTotal() => ManorCoupons.All.Sum(c => Game.CouponCount(c.Id));
        if (!restart)
            File.WriteAllLines(balancePath, [Game.Experience.ToString(), Game.Coins.ToString(),
                Game.BonusCurrency.ToString(), CouponTotal().ToString()]);
        int[] before = File.ReadAllLines(balancePath).Select(int.Parse).ToArray();
        void CheckWallet(int gain) => Require(Game.Experience == before[0] + gain && Game.Coins == before[1] &&
            Game.BonusCurrency == before[2] && CouponTotal() == before[3],
            $"animal care awarded {gain} XP, balance {Game.Experience}/{Game.Coins}/{Game.BonusCurrency}/{CouponTotal()}");

        Tap(new(81,710));
        if (!restart)
        {
            Tap(new(201,515));  // Recommended residents.
            Tap(new(196,466));  // 栗子 is the second recommendation, after 摩乐乐.
            yield return true;
            Require(!Game.IsNeighborFriend("neighbor1") && GuestAnimalCareTargets.Count == 0 && GuestAnimalCareFlags.Count == 0,
                "before accepting a friendship, previewing the ordinary estate produces no soap flags");
            MatchScreenArt(Capture("neighbor-preview"), "FriendInviteAdd", 163, 73, 8);
            Tap(new(193,103));
            yield return true;
            Capture("neighbor-added");
            Tap(new(512,464));
            yield return true;
            Require(Game.IsNeighborFriend("neighbor1") && GuestAnimalCareTargets.Count == 0,
                "adding the friend succeeds, but washing unlocks only after entering from the friend list");
            ExitSiltEstate();
            Tap(new(81,710));
        }
        // The ordinary friend's eighth sign is reached through the original horizontally scrolling village.
        for (int i = 0; i < 8; i++) Key(KeyCode.Right);
        Key(KeyCode.Return);
        yield return true;
        Require(Game.IsNeighborFriend("neighbor1"), "friend list keeps the added neighbor");
        if (restart)
        {
            CheckWallet(400);
            Require(GuestAnimalCareTargets.Count == 0 && GuestAnimalCareFlags.Count == 0,
                "cold return on the same manor day does not regenerate used or untouched flags");
            foreach (bool f in PanToSweepRoom(new(4620,180))) yield return f;
            Tap(new Vector2(4620,160) - GuestVisitCamera);
            yield return true;
            Require(!IsWashingGuestAnimal && GuestAnimalCareFlags.Count == 0, "revisiting the cow cannot trigger another wash");
            CheckWallet(400);
            Capture("animal-care-after-restart");
            Console.WriteLine($"Cold restart: friend retained; zero flags; XP {before[0]} -> {Game.Experience}, beans {Game.Coins}, shells {Game.BonusCurrency}, coupons {CouponTotal()}.");
            foreach (bool frame in VerifyCareFriendRemoval()) yield return frame;
            CheckWallet(400);
            yield break;
        }

        var chosen = GuestAnimalCareTargets.ToArray();
        Require(chosen.Length == 3 && chosen.Any(t => t.Instance == cowA && t.ObjectId == 14164) &&
            chosen.Any(t => t.Instance == cowB && t.ObjectId == 14164) && chosen.Any(t => t.Instance == cat && t.ObjectId == 14159),
            "the archived summer scene supplied its two separate cows and one black cat");
        CheckWallet(0);
        foreach (bool frame in PanToSweepRoom(chosen.Single(t => t.Instance == cowA).World)) yield return frame;
        var first = GuestAnimalCareFlags.Single(f => f.Instance == cowA).Point;
        using var content = new ManorContent(Resources);
        var flag = content.Picture("ProductionFlag");
        var soap = content.Picture("FriendSoapIcon");
        int[] flags = Capture("animal-care-soap-flags");
        int soapLeft = (int)first.X - soap.Width / 2;
        int soapTop = (int)Math.Round(first.Y + flag.Height * .5 - .6f * flag.Height - .5f * soap.Height);
        MatchScreenArt(flags, "FriendSoapIcon", soapLeft, soapTop, 8);
        var worldSoapBase = GuestVisitCamera + first + new Vector2(0, flag.Height / 2);
        SweepTouch(first, InputTouchState.Pressed);
        Require(!IsWashingGuestAnimal, "pressing alone leaves the target and reward pending");
        CheckWallet(0);
        SweepTouch(first, InputTouchState.Released);
        Require(IsWashingGuestAnimal && GuestAnimalCareTargets.All(t => t.Instance != cowA),
            "releasing the soap flag begins washing this animal");
        CheckWallet(200);
        base.OnUpdate(TimeSpan.FromSeconds(.23));
        yield return true;
        Require(IsWashingGuestAnimal, "the repeated soap frames are playing");
        var topLeft = worldSoapBase - GuestVisitCamera - new Vector2(40,57);
        VerifyFoamPixels(content, Capture("animal-care-soap-animation"), (int)topLeft.X, (int)topLeft.Y);
        Tap(first);
        CheckWallet(200);
        for (int i = 0; i < 12 && IsWashingGuestAnimal; i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
        yield return true;
        Require(!IsWashingGuestAnimal && GuestAnimalCareTargets.Count == 2, "finishing the wash leaves the other two instances available");
        CheckWallet(200);
        Capture("animal-care-experience");
        foreach (bool frame in PanToSweepRoom(chosen.Single(t => t.Instance == cowB).World)) yield return frame;
        var second = GuestAnimalCareFlags.Single(f => f.Instance == cowB).Point;
        Tap(second);
        Require(IsWashingGuestAnimal && GuestAnimalCareTargets.Single().Instance == cat,
            "the second cow's separate instance pays even though it has the same object ID");
        CheckWallet(400);
        ExitSiltEstate();
        yield return true;
        CheckWallet(400);
        Console.WriteLine($"Ordinary recommendation became a friend; selected cow {cowA}, cow {cowB}, cat {cat}. Both cows paid 200 XP individually, a repeated touch paid zero. Exited during the second wash with the black cat untouched. XP {before[0]} -> {Game.Experience}.");
    }

    private IEnumerable<bool> VerifyCareFriendRemoval()
    {
        bool IsSavedFriend()
        {
            var saved = Storage.UserData.Read("manor/home.bin");
            if (saved == null || !FarmGame.TryLoad(Game.Map, saved, testTime, out var farm))
                throw new InvalidDataException("Could not reopen the active manor to verify the friend list.");
            return farm.IsNeighborFriend("neighbor1");
        }
        Key(KeyCode.Escape); yield return true;
        // The keyboard kept the eighth wooden sign in view when the visitor returned to the list.
        const int removeLeft = 970, removeTop = 122;
        var removeCenter = new Vector2(removeLeft + 21, removeTop + 21);
        int[] contact = Capture("friend-removal-sign");
        MatchScreenArt(contact, "FriendRemove", removeLeft, removeTop, 8);
        Tap(removeCenter); yield return true;
        Capture("friend-removal-question");
        Tap(new(612,464)); yield return true;
        Require(Game.IsNeighborFriend("neighbor1") && IsSavedFriend(), "cancelling deletion preserves the friend in memory and on disk");
        MatchScreenArt(ReadFrame(), "FriendRemove", removeLeft, removeTop, 8);
        Tap(removeCenter); Tap(new(447,464)); yield return true;
        Require(!Game.IsNeighborFriend("neighbor1") && !IsSavedFriend(), "confirming removes the neighbor in the active manor save");
        var remaining = Capture("friend-removed-directory");
        Require(Changed(contact, remaining, new(removeLeft, removeTop, 43, 43)) > 200,
            "the ordinary friend's sign disappears from the directory");
        // Reopen the list at its left edge so the recommendation sign is visible on any viewport.
        Key(KeyCode.Escape); Require(InManor, "a single back action from the root friend directory returns home");
        Tap(new(81,710)); Tap(new(201,515)); yield return true;
        foreach (bool frame in VerifyCareQuickAdd()) yield return frame;
        Require(Game.IsNeighborFriend("neighbor1") && IsSavedFriend(), "the recommendation sign restores the local friend directly");
        Console.WriteLine("Directory delete: original sign -> cancel kept the friend -> confirm removed the sign and saved it -> recommendation sign restored the friend; wash XP unchanged.");
    }

    private IEnumerable<bool> VerifyCareQuickAdd()
    {
        MatchScreenArt(Capture("friend-back-in-recommendations"), "FriendRecommendAdd", 299, 435, 8);
        Tap(new(327,463)); yield return true;
        int[] actual = Capture("friend-recommendation-readded");
        using var content = new ManorContent(Resources);
        using var expected = Render.GraphicsDriver.CreateRenderTarget(146,62);
        Render.CreateGraphics(expected).DrawImage(content.Picture("TravelConfirm"),0,0,146,62);
        var pixels = new int[146*62];
        Render.GraphicsDriver.GetImageData(expected,pixels);
        int matching = 0, solid = 0;
        for (int y=2; y<60; y+=2)
            for (int x=2; x<144; x+=2)
            {
                int source = pixels[y*146+x];
                if ((uint)source>>24 != 255) continue;
                solid++;
                if (source == actual[(449+y)*Width+448+x]) matching++;
            }
        Require(solid > 1000 && matching >= solid * .97, $"type 8 draws its 146×62 confirm button at (448,449): {matching}/{solid} pixels");
        Tap(new(587,485)); yield return true;
        MatchScreenArt(ReadFrame(), "FriendsReturn", 5, 664, 8);
        Require(Game.IsNeighborFriend("neighbor1") && ReadIslandEstate().IsNeighborFriend("neighbor1"),
            "the 1.2-scale edge dismisses the message, returning to the recommendation list with the relationship saved");
        Console.WriteLine($"Type 8 recommendation: {matching}/{solid} pixels matched the 146x62 scaled button; (587,485), outside the former 122x52 box, closed the notice.");
    }

    private void VerifyFoamPixels(ManorContent content, int[] screen, int left, int top)
    {
        var sheet = content.Picture("FriendSoapFrames");
        var source = new int[sheet.Width * sheet.Height];
        Render.GraphicsDriver.GetImageData(sheet,source);
        for (int frame = 0; frame < 5; frame++)
        {
            int solid = 0, matching = 0;
            for (int y = 0; y < 57; y++)
                for (int x = 0; x < 80; x++)
                {
                    int expected = source[y * sheet.Width + frame * 80 + x];
                    if ((uint)expected >> 24 != 255) continue;
                    solid++;
                    if (screen[(top+y)*Width+left+x] == expected) matching++;
                }
            if (solid > 300 && matching >= solid * .9) return;
        }
        throw new InvalidOperationException($"No original 80×57 soap animation frame at ({left}, {top}).");
    }
}
