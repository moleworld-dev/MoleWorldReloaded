using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandExpansion(string session, Action travel)
    {
        IslandSave Read() => ReadAccountIsland();
        using var art = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(art.Data("GoldenIslandMap"),IslandJson.Default.IslandMap)!;
        var offers = JsonSerializer.Deserialize(art.Data("IslandStoreCatalog"),IslandStoreJson.Default.IslandStoreCatalog)!;
        bool reload = session == "island-expansion-reload", low = session == "island-expansion-level";
        if (!reload)
        {
            int xp = IslandStoryLevelXp(low ? 18 : 32);
            Require(Game.BeginFishing() && Game.CompleteFishing(1,xp-Game.Experience),"Mainland level fixture.");
            var seed = new GoldenIslandGame(map,null,Game.Experience,()=>CurrentTime.ToUnixTimeSeconds());
            seed.State.Coins = low ? 100_000 : 9_999;
            seed.State.Experience = 0;
            seed.State.Potatoes = 1_000;
            seed.State.HasCollected = true;
            seed.State.Story = new(){LastQuestChapter=2};
            InstallIslandFixture(seed.State);
        }
        travel();
        yield return true;
        var view = ActiveIslandView!;
        var beforeCamera = low ? ReadFrame() : null;
        void OpenLand()
        {
            // Walking to a purchased tile advances the clock 40 s. The two signs slide away at 21 s.
            if (view.BuildSign.Y >= Height)
            {
                var point = new InputPoint(Viewport.Transform.LogicalToPixels(512, 340));
                Input.Dispatch(InputEvent.Mouse(new(point, InputButtonState.Pressed, InputButtonState.Released, 0)));
                base.OnUpdate(TimeSpan.FromSeconds(.31));
                Input.Dispatch(new InputEvent { Kind = InputEventKind.CancelMouse });
                base.OnUpdate(TimeSpan.Zero);
                Require(view.BuildSign.Y + view.BuildSign.Height <= Height, "Wake the menu before the next expansion.");
            }
            Tap(new(945,718));
            Require(view.InIslandStore, "Original build hammer opened the store.");
            Tap(new(96,376)); Tap(new(787,621));
            Require(view.SelectedStoreId == 20201, "Ability tab starts with the four original boost cards.");
        }
        void Focus(int index)
        {
            if(index==0) return;
            for(int i=0;i<index/2;i++) Key(KeyCode.Down);
            if(index%2!=0) Key(KeyCode.Right);
        }
        void Buy() => Tap(new(266,683));
        if (reload)
        {
            var before=Read();
            Require(before.Expansion==4 && before.Position==new IslandTile(13,20),"Western shoreline and player position survived process restart.");
            OpenLand(); Focus(7); Buy(); yield return true;
            Require(view.InIslandStore && Read().Coins==before.Coins && Read().MedalDates.Count==before.MedalDates.Count,"Previously owned final land cannot be bought or rewarded twice.");
            Capture("island-expansion-owned"); Tap(new(512,464));
            yield break;
        }
        OpenLand();
        Focus(4); Require(view.SelectedStoreId==31001,"First land follows the four booster cards.");
        var opening=Read();
        if (low)
        {
            const string photoKey = "manor/photos/latest.png";
            Require(Storage!.UserData.Read(photoKey) == null, "island camera test starts without a photo");
            Tap(new(865,142));
            yield return true;
            Require(InStoreCamera && view.InIslandStore && CameraFrameId == 91000 && Storage.UserData.Read(photoKey) == null,
                "the island camera button opens an unframed viewfinder without taking a photo");
            var viewfinder = Capture("island-camera-viewfinder");
            int differences = 0;
            for (int y = 200; y < 560; y += 8)
                for (int x = 100; x < 900; x += 8)
                    if (beforeCamera![y * Width + x] != viewfinder[y * Width + x]) differences++;
            Require(differences < 450, "the viewfinder shows the island terrain from the active island viewport");
            Tap(new(948,716));
            yield return true;
            Require(!InStoreCamera && ActiveIslandView == view && view.InIslandStore && view.SelectedStoreId == 31001 &&
                Storage.UserData.Read(photoKey) == null, "returning without a shutter restores the same island shelf and offer");
            Capture("island-camera-returned-shelf");
            Console.WriteLine("D3D11 island camera: active island viewfinder, no capture on entry, and original shelf selection restored.");
            Buy(); yield return true;
            Require(view.InIslandStore && Read().Expansion==0 && Read().Coins==opening.Coins,"Below level 22 cannot buy, regardless of funds.");
            Capture("island-expansion-level-lock"); Tap(new(512,464));
            yield break;
        }
        Key(KeyCode.Right); Buy(); yield return true;
        Capture("island-expansion-prerequisite");
        Tap(new(612,464)); Require(view.SelectedStoreId==31002 && Read().Expansion==0 && Read().Coins==opening.Coins,"Cancel prerequisite purchase.");
        Buy(); Tap(new(447,464)); Require(view.SelectedStoreId==31001,"Original prerequisite prompt opens the required object.");
        Buy(); yield return true;
        Capture("island-expansion-low-coins"); Tap(new(612,464));
        Require(view.InIslandStore && Read().Coins==opening.Coins,"Insufficient-funds dialog canceled without payment.");
        Buy(); Tap(new(447,464)); Require(view.SelectedStoreId==25001,"Insufficient funds opens the original shell-to-coin shop.");
        Focus(4);
        Buy(); Tap(new(612,464));
        Require(Read().Potatoes==opening.Potatoes && Read().Coins==opening.Coins,"Cancel actual premium exchange.");
        Buy(); Tap(new(447,464));
        for(int i=0;i<2;i++)
        {
            Tap(new(945,718)); Tap(new(720,376)); Focus(4); Buy(); Tap(new(447,464));
        }
        Require(Read().Coins==129_999 && Read().Potatoes==250,"Three actual 40,000-coin packs, 250 shells each.");
        IslandTile[] added = [new(84,33),new(51,21),new(33,21),new(13,20)];
        int[] medals = [6,7,22,23];
        for(int i=0;i<4;i++)
        {
            var expansion=map.Economy.Expansions[i];
            if(i==0)
            {
                Tap(new(945,718)); yield return true; Capture("island-expansion-store");
                Tap(new(96,376)); yield return true; Capture("island-expansion-building-categories");
                Tap(new(787,621));
            }
            else OpenLand();
            Focus(i+4);
            Require(view.SelectedStoreId==expansion.Id,"Source order for each land.");
            if(i==0)
            {
                yield return true;
                var screen=Capture("island-expansion-land-offer");
                var r=offers.Frames["31001"];
                MatchScreenArt(screen,"IslandStoreOffers",157-r[2]/2,453-r[3]/2,8,new(r[0],r[1],r[2],r[3]));
                Tap(new(963,108)); Tap(new(963,108)); Tap(new(963,108));
                Require(!view.InIslandStore && Read().Expansion==0 && Read().Coins==129_999,"Backing out of the offer cancels before spending.");
                OpenLand();Focus(4);
            }
            var before=Read(); Buy(); var after=Read();
            var award=map.Economy.Achievements!.Single(m=>m.Id==medals[i]);
            Require(!view.InIslandStore && after.Expansion==i+1 && after.Coins==before.Coins-expansion.Coins+award.Gold &&
                    after.MedalDates.ContainsKey(award.Id),"Ordinary buy applies one map bit, exact price and one expansion award.");
            var site=added[i];
            Require(expansion.Extra.Any(p=>IslandTile.Read(p)==site),"Test uses newly opened terrain.");
            for (int t=0;t<65 && view.IslandTileScreen(site).X<250;t++) Key(KeyCode.Left);
            for (int t=0;t<65 && view.IslandTileScreen(site).X>760;t++) Key(KeyCode.Right);
            for (int t=0;t<40 && view.IslandTileScreen(site).Y>635;t++) Key(KeyCode.Down);
            for (int t=0;t<40 && view.IslandTileScreen(site).Y<200;t++) Key(KeyCode.Up);
            var p=view.IslandTileScreen(site);
            Require(p.X is >0 and <1024 && p.Y is >100 and <668,"Camera can reveal the new terrain.");
            Tap(p);
            for(int n=0;n<160;n++) base.OnUpdate(TimeSpan.FromSeconds(.25));
            Require(Read().Position==site,"Walk and save on newly purchased terrain "+expansion.Id);
            yield return true;
            Capture("island-expansion-coast-"+(i+1));
        }
        Require(Read().Coins==39_999,"Four source costs total 100,000; four original land medals total 10,000 coins.");
        Key(KeyCode.Escape);
        Require(InManor,"Return safely to main manor before restart.");
    }
}
