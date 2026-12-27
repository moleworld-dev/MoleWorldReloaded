using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyBranTutorial(bool reload, Action travel)
    {
        using var art = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(art.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
        if (!reload)
        {
            Require(Game.BeginFishing() && Game.CompleteFishing(1, IslandStoryLevelXp(18) - Game.Experience),
                "Reach level 18 and fly to the island.");
            Game.ApplyIslandAccountChange(10_000, 10, 0);
        }
        travel();
        yield return true;
        var view = ActiveIslandView ?? throw new InvalidDataException("Expected Golden Island.");
        void Confirm() => Tap(new(893, 703));
        void Receipt(int id)
        {
            var receipt = ReadAccountIsland();
            Require(view.InBranQuest && receipt.PendingBranReward == id && receipt.AcceptedBranQuest == id,
                $"Quest {id} still awaits a tap.");
            Confirm();
            Require(ReadAccountIsland().PendingBranReward == 0, $"Redeem {id}.");
        }
        void CenterOn(System.Numerics.Vector2 screen) => view.Pan((int)(512 - screen.X), (int)(400 - screen.Y));
        void Talk()
        {
            CenterOn(view.IslandResidentTouchPoint(101));
            Tap(view.IslandResidentTouchPoint(101));
            Require(view.InBranQuest, "Bran offers the next quest when tapped.");
        }
        if (reload)
        {
            var before = ReadAccountIsland();
            Capture("06-bran-return-receipt");
            Receipt(6);
            Require(!view.InBranQuest && !InIslandStory && ReadAccountIsland() is { NextQuest: 7, AcceptedBranQuest: 0 } paid &&
                paid.Experience == before.Experience + 360, "Claim after restarting, next task waits for Bran.");
            Talk();
            Confirm();
            Require(ReadAccountIsland() is { AcceptedBranQuest: 7, TaskProgress: 0 } && !view.InIslandStore,
                "The starter shop is excluded from the two new fruit stores.");
            Talk();
            yield return true;
            Capture("07-bran-progress");
            Confirm();
            Require(ReadAccountIsland().Experience == before.Experience + 360, "Reopening an active quest pays nothing.");
            Key(KeyCode.Escape);
            var next = ReadAccountIsland();
            next.NextQuest = 10;
            next.AcceptedBranQuest = 0;
            next.Story!.LastQuestChapter = 6;
            InstallIslandFixture(next);
            travel();
            view = ActiveIslandView!;
            Talk();
            Confirm();
            yield return true;
            Require(view.InIslandStore && view.SelectedStoreId == 32017 && ReadAccountIsland().AcceptedBranQuest == 10,
                "After the tutorial accepting a purchase opens the requested item.");
            Capture("08-bran-shop-target");
            yield break;
        }

        FinishIslandStory(1);
        var house = view.HouseFlagBounds();
        Tap(new(house.X + house.Width / 2, house.Y + house.Height / 2));
        for (int i = 0; i < 30; ++i) base.OnUpdate(TimeSpan.FromSeconds(.25));
        Receipt(1);
        FinishIslandStory(2);
        var opening = ReadAccountIsland();
        Require(opening.AcceptedBranQuest == 2, "Accept cactus quest.");
        Tap(new(945, 718));
        Tap(new(304, 376));
        Tap(new(787, 356));
        for (int n = 0; n < 110 && view.SelectedStoreId != 32020; n++) Key(KeyCode.Right);
        Require(view.SelectedStoreId == 32020, "Select the original cactus.");
        Tap(new(266, 683));
        yield return true;
        Capture("01-bran-first-preview");
        for (int n = 1; n <= 4; n++)
        {
            var probe = ReadIslandModel(map, () => CurrentTime.ToUnixTimeSeconds());
            probe.ChooseDecor(probe.Decor(32020), fromStore: true);
            var spot = map.Walkable.Select(IslandTile.Read)
                .OrderBy(t => System.Numerics.Vector2.DistanceSquared(t.Center, view.IslandEditSite!.Value.Center))
                .First(t => probe.CanPlacePending(t, false));
            ConfirmIslandDraft(view, spot);
            yield return true;
            var state = ReadAccountIsland();
            Require(state.Cacti.Count == n && state.TaskProgress == n && state.Coins == opening.Coins - n * 600 &&
                view.InIslandEdit && view.InBranQuest == (n == 4), $"Purchase {n} starts one free preview.");
        }
        Capture("02-bran-cactus-receipt");
        var earned = ReadAccountIsland();
        Receipt(2);
        FinishIslandStory(3);
        yield return true;
        var paidCacti = ReadAccountIsland();
        Require(view.InIslandEdit && !view.InBranQuest && paidCacti.Potatoes == earned.Potatoes + 6 &&
            paidCacti.Experience == earned.Experience + 160 && paidCacti.Popularity == earned.Popularity + 100,
            "Resume the placement preview after the award and chapter.");
        Capture("03-bran-next-preview");
        Key(KeyCode.Escape);
        Require(view.InBranQuest && ReadAccountIsland().Cacti.Count == 4 && ReadAccountIsland().Coins == earned.Coins,
            "Cancel the fifth preview and receive the next offer.");
        Confirm();
        var apartment = map.Objects.Single(o => o.Id == 30001);
        System.Numerics.Vector2 Door() => view.IslandObjectScreen(30001, new(apartment.X, apartment.Y));
        CenterOn(Door());
        Tap(Door());
        Require(InIslandApartment, "Open the apartment.");
        Tap(new(858, 545));
        yield return true;
        Require(!InIslandApartment && ReadAccountIsland().Hiring == 1, "A confirmed hire closes the apartment.");
        Capture("04-bran-hire-receipt");
        Receipt(3);
        Require(view.InBranQuest && ReadAccountIsland().AcceptedBranQuest == 0, "Offer task four automatically.");
        Confirm();
        Tap(Door());
        Tap(new(766, 679)); Tap(new(447, 464));
        Receipt(4);
        FinishIslandStory(4);
        var shop = ReadAccountIsland().Shops.Single(s => s.Starter);
        CenterOn(view.ShopScreenPoint(shop.Site));
        Tap(view.ShopScreenPoint(shop.Site));
        Tap(new(938, 679)); Key(KeyCode.Return);
        Require(ReadAccountIsland().MelonReady > 0, "Start selling a watermelon.");
        Tap(view.ShopScreenPoint(shop.Site));
        Tap(new(776, 679)); Tap(new(447, 464));
        yield return true;
        Capture("05-bran-sale-receipt");
        Receipt(5);
        FinishIslandStory(5);
        var flag = view.ShopFlagAt(shop);
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        yield return true;
        Require(view.InBranQuest && ReadAccountIsland() is { PendingBranReward: 6, MelonReady: 0 },
            "Save a pending collection receipt before restarting.");
    }
}
