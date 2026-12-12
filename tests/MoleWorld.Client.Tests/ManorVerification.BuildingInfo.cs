using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal int BuildingDetailSession { get; init; }

    private IEnumerable<bool> VerifyBuildingDetail()
    {
        int id = BuildingDetailSession;
        var site = new Tile(94,9);
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var map = scene.Map;
        var state = FarmGame.CreateEstate(map,CurrentTime,id == 6005
            ? [new(site,id,0,2,86340)]
            : [new(site,id,0,4,0)]);
        if (id == 6005)
        {
            typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(state,77850);
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(state,53);
            PrepareHandoffBookmark(23);
            Storage.UserData.Write("manor/home-level.bin",BitConverter.GetBytes(state.Level));
        }
        if (id == FarmGame.GoodsWarehouseId)
        {
            var cheap = new Tile(84,12);
            var premium = new Tile(86,15);
            state = FarmGame.CreateEstate(map,CurrentTime,[new(site,id,0,4,0),new(cheap,14001,0,4,0),new(premium,14145,0,4,0)]);
            Require(state.StoreStructure(cheap,CurrentTime) && state.StoreStructure(premium,CurrentTime),"Stock an original gold flower and shell handcart");
        }
        Storage!.UserData.Write("manor/home.bin",state.Save());
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        if (id == 6005) base.OnActiveChanged(true);
        void TapOscar()
        {
            var merchant = OscarOnMap ?? throw new InvalidOperationException("Oscar was missing from the manor.");
            bool eligible = id == FarmGame.GoodsWarehouseId && Game.HasReclaimableGoods;
            Require(merchant.Prompt == eligible, "Oscar's map prompt follows the current warehouse inventory.");
            var camera = scene.Center(site) - ToScreen(site);
            var actorTile = scene.Pick(merchant.Screen + camera);
            PanManorTo(new(actorTile.X, 14), new(505, 400));
            Tap(OscarOnMap!.Value.Screen);
            Require(OscarOnMap?.Action == 6 && (Audio == null || new[] { 145, 188, 189, 190 }.Any(PlayingFarmSound)),
                "Tapping Oscar starts his greeting and plays one of the four original voices.");
        }
        Tap(ToScreen(site));
        if (id == 6005)
        {
            Require(InConstructionInfo && Game.GetConstructionQuote(site,CurrentTime) is { Shells: 1 } &&
                PlayingFarmSound(32) == (Audio != null),
                "The clinic worksite opens the original construction panel with a one-shell quote");
            yield return true;
            Capture("clinic-under-construction");
            byte[] pendingClinic = Game.Save();
            int beforeCompletion = Game.Experience;
            testTime = CurrentTime.AddMinutes(2);
            base.OnUpdate(TimeSpan.FromMilliseconds(20));
            Require(Game.GetLand(site) == LandStage.Ready && Game.Experience == beforeCompletion + 162,
                "The clinic finishes through the ordinary construction clock and pays its one-time experience");
            if (InConstructionInfo) Key(KeyCode.Escape);
            Require(Game.CanClaimQuest, "Completing the clinic satisfies quest 53 without claiming its separate reward");
            yield return true;
            if (!InManor) Key(KeyCode.Escape);
            Require(InManor, "Return to the manor after the quest completion prompt");
            int coins = Game.Coins, experience = Game.Experience, residents = Game.ResidentCount;
            Tap(ToScreen(site));
            Require(InManor && !InBuildingInfo,
                "Finished clinic tap stays in the manor without walking");
            Require(PlayingFarmSound(6005) == (Audio != null), "Finished clinic tap plays its property sound when an audio device is available");
            Require(
                Game.GetProduction(site,CurrentTime) == null &&
                Game.ArcadeRoomGame(site) == 0 && Game.Coins == coins && Game.Experience == experience && Game.ResidentCount == residents,
                "The finished clinic leaves the player in the manor with no clinic action or reward");
            DateTimeOffset returnTime = CurrentTime.AddDays(2);
            Require(FarmGame.TryLoad(map,pendingClinic,returnTime,out var restored), "Load the clinic worksite after two offline days");
            returnTime = returnTime.AddSeconds(1);
            restored.Update(1,returnTime);
            Require(restored.GetLand(site) == LandStage.Ready &&
                restored.GetProduction(site,returnTime) == null && restored.Experience == experience &&
                restored.Coins == coins && restored.ResidentCount == residents,
                "Returning offline completes clinic construction once without medical effects or recurring output");
            yield return true;
            Capture("clinic-finished-tap");
            Console.WriteLine($"Clinic 6005 passed: one-shell construction quote, +162 experience, quest 53 ready, completed tap and offline recovery (audio device={Audio != null}).");
            yield break;
        }
        Require(InBuildingInfo && InformationBuildingSite == site,"Map building body opens its own information page: " + id);
        yield return true;
        var pixels = Capture("building-info-" + id);
        MatchScreenArt(pixels,"FieldClose",945,10,9);
        MatchScreenArt(pixels,"FieldEdge",683,0,10,new Rect(0,0,24,143));
        if (id == 5001)
        {
            MatchScreenArt(pixels,"BuildingRemodel",763,691,9);
            MatchScreenArt(pixels,"BuildingUpgrade",763,631,9,new Rect(0,0,77,50));
            Tap(new(854,717));
            Require(!InBuildingInfo,"The dedicated house remodelling menu opens");
        }
        else if (id is 6003 or 6006)
        {
            MatchScreenArt(pixels,"FieldTimer",729,536,9,new Rect(0,0,46,24));
            MatchScreenArt(pixels,"BuildingUpgrade",763,654,9,new Rect(0,0,77,50));
            Key(KeyCode.Escape);
            Require(InManor,"Return from producer information");
            if (id == 6003)
            {
                TapOscar(); yield return true;
                Capture("oscar-needs-warehouse");
                Tap(new(447,464)); yield return true;
                Require(!InManor && !InBuildingInfo, "Accepting Oscar's warehouse offer takes the player to the shop.");
                Capture("oscar-warehouse-in-shop");
                Console.WriteLine("Oscar: missing warehouse opens the original offer and highlights warehouse 14152 in the shop.");
            }
        }
        else if (id == 6011)
        {
            MatchScreenArt(pixels,"BuildingMusicReset",758,594,9);
            MatchScreenArt(pixels,"BuildingMusicChange",758,664,9);
            Tap(new(854,695));
            Require(InMusicHall,"The record catalogue opens from the music hall");
        }
        else if (id is 14152 or 16059)
        {
            int y = id == 14152 ? 579 : 657;
            MatchScreenArt(pixels,"BuildingWarehouse",773,y-26,9);
            if (id == 14152) MatchScreenArt(pixels,"BuildingReclaim",773,631,9);
            Tap(new(854,y));
            Require(InPhysicalStock,"The room opens its own warehouse");
            if (id == FarmGame.GoodsWarehouseId)
            {
                Key(KeyCode.Escape);
                Tap(ToScreen(site)); Tap(new(854,657));
                Require(InBuildingReclaim && PlayingFarmSound(33),"The second button opens Oscar’s recycle shop with its original sound");
                int coins = Game.Coins;
                Tap(new(544,478));
                Require(InBuildingReclaim && Game.Coins == coins && PlayingFarmSound(58),"Empty sale stays in the shop");
                Tap(new(363,485));
                Tap(new(980,478));
                Require(InManor && Game.StoredCount(14001)==1 && Game.StoredCount(14145)==1 && Game.Coins==coins,"Cancel leaves all goods and coins intact");
                yield return true;
                TapOscar(); yield return true;
                var talk = Capture("oscar-reclaim-dialogue");
                MatchScreenArt(talk, "BuildingOscarReclaim", 832, 527, 9);
                MatchScreenArt(talk, "TravelCancel", 832, 677, 9);
                Tap(new(893,703));
                Require(InManor && Game.Coins == coins && Game.HasReclaimableGoods, "Canceling Oscar's dialogue keeps the goods in storage.");
                base.OnUpdate(TimeSpan.FromSeconds(3)); yield return true;
                TapOscar();
                Tap(new(893,553)); yield return true;
                Require(InBuildingReclaim, "The merchant opens the same two warehouse stacks as the building.");
                var shop = Capture("building-reclaim-quote");
                MatchScreenArt(shop,"BuildingOscar",0,145,9);
                MatchScreenArt(shop,"BuildingSale",480,454,9);
                // JunkShopCell is 209 wide. The two cells are centred as a group with a 10-point inset.
                Tap(new(473,738)); Tap(new(682,738)); Tap(new(577,738));
                Require(Game.StoredCount(14001)==1 && Game.StoredCount(14145)==1,"Editing quantities never removes a stored object");
                Tap(new(363,485));
                yield return true;
                shop = Capture("building-reclaim-basket");
                MatchScreenArt(shop,"BuildingCheck",340,467,9);
                Tap(new(544,478));
                Require(InManor && Game.Coins == coins + 453 && Game.StoredCount(14001)==0 && Game.StoredCount(14145)==0,
                    "Gold flower recycles for 3 beans, shell handcart for 450, only after sale");
                Require(FarmGame.TryLoad(map,Storage.UserData.Read("manor/home.bin")!,CurrentTime,out var restored) &&
                    restored.Coins == coins + 453 && restored.StoredCount(14001)==0 && restored.StoredCount(14145)==0,
                    "The on-disk transaction debits both warehouse stacks and credits beans");
                yield return true;
                Capture("building-reclaim-proceeds");
                base.OnUpdate(TimeSpan.FromSeconds(3)); yield return true;
                TapOscar(); yield return true;
                Capture("oscar-empty-warehouse");
                Tap(new(520,464));
                Require(InManor && Game.Coins == coins + 453, "Dismissing the empty-warehouse notice preserves the sale.");
                Console.WriteLine("Oscar: greeting, inventory prompt, original dialogue, 453-bean sale, disk reload and empty-warehouse notice verified.");
            }
        }
        else
        {
            Tap(new(980,43));
            Require(InManor,"Clinic and kiosk close to the manor");
        }
    }
}
