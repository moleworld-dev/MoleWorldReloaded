using WindEngine.Input;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    // -[VillageLayer checkSpecailZone:] receives an original top-down map point.
    private static readonly Rect IslandPlane = new(10, 360, 180, 150);
    private GoldenIslandView? island;
    private int islandArrivalLevel;
    private double islandTimer;
    private Vector2 islandPointer;
    internal GoldenIslandView? ActiveIslandView => island;
    internal bool InIslandStory => page == Page.Island && island?.IsReadingStory == true;
    private Rect IslandViewport => island?.Viewport ?? DesignViewport;
    internal bool InIslandApartment => page == Page.Island && island?.InApartment == true;
    internal bool InIslandMedals => page == Page.Island && island?.InMedalBook == true;
    internal int SelectedIslandMedal => InIslandMedals ? island!.SelectedMedal : 0;

    private void TryVisitIsland()
    {
        if (Game.Level < 18)
        {
            OfferIslandDeparture();
            return;
        }
        island = new(content, Game.GoldenIslandSave, Game.Experience, () => CurrentTime.ToUnixTimeSeconds(), portraits, Journal, PlayFarmSound, account: Game)
            {
                RequestStoreCamera = OpenStoreCamera, IsNightEffectsEnabled = () => NightEffectsEnabled,
                RequestStoreVip = () => ShowVipDetails(Page.Island), RequestFreeShells = OpenFreeShells,
                StoreMilliseconds = () => CurrentTime.ToUnixTimeMilliseconds(),
                CreateIslandNight = () => new(content, Resources, Render),
                PlayDecorSound = PlayObjectTouchSound, RequestWashRoom = (target, practice) => OpenWashRoom(target, practice)
            };
        Rect view = ScreenViewport;
        island.SetMapViewport(view, SafeUiViewport(view));
        islandArrivalLevel = Game.Level;
        page = Page.Island;
        SyncIslandStoryMusic();
        Game.VisitGoldenIsland();
        SaveProgress();
        islandTimer = 0;
    }

    private void UpdateIsland(double dt)
    {
        bool reading = InIslandStory;
        island!.Update(dt, !farmAudioSuspended,
            page == Page.Island && !mouseDown && finger == null && keys.PressedKeys.Count == 0);
        if (reading != InIslandStory) { SyncIslandStoryMusic(); SaveProgress(); }
        islandTimer += dt;
        if (islandTimer >= 2) { SaveProgress(); islandTimer = 0; }
    }

    private bool SaveGuestShellTreeWater(GoldenIslandGame model)
    {
        Game.SetGoldenIslandSave(model.ExportSave());
        Game.SyncIslandWateringExperience(model.State.ShellTreeWateringExperience.GetValueOrDefault(SaveKey));
        SaveProgress();
        return Storage == null || savedRevision == Game.Revision;
    }

    private void IslandClick(Vector2 point)
    {
        island!.Click(point);
        FinishIslandInput();
    }

    private void FinishIslandInput()
    {
        island!.RefreshStory();
        SyncIslandStoryMusic();
        if (island.TakeExitRequest(out bool friends)) LeaveIsland(friends);
        else SaveProgress();
    }

    private void LeaveIsland(bool friends = false)
    {
        SaveProgress();
        if (Storage != null && savedRevision != Game.Revision) return;
        island?.Dispose();
        island = null;
        ReturnToManorMap();
        SyncIslandStoryMusic();
        if (friends) OpenVisits();
    }

    private void SyncIslandStoryMusic()
    {
        // NewSceneStory.playStepBGM plays sound 43 on entering a section.
        if (InIslandStory) PlayStoryTrack("STORY_001");
        else if (playingStoryTrack != null) EndStoryMusic();
    }

    private void IslandKey(KeyCode key)
    {
        island!.WakeMenu();
        if (!InIslandStory && island.IslandStoreKey(key)) { SaveProgress(); return; }
        if (InIslandStory)
        {
            if (key is KeyCode.Escape or KeyCode.Back) LeaveIsland();
            else { island!.StoryKey(key); FinishIslandInput(); }
            return;
        }
        if (island!.BranKey(key) || island.DecorConstructionKey(key) || island.WashRoomBuildingKey(key) ||
            island.ShellTreeKey(key) || island.IslandEditKey(key) || island.CafeKey(key) || island.ShipKey(key) ||
            island.OnlineRewardKey(key) ||
            island.RestaurantKey(key) || island.ApartmentKey(key) || island.MedalKey(key) || island.IslandDailyKey(key))
        {
            FinishIslandInput();
            return;
        }

        if (key == (KeyCode)'J') { island.OpenIslandDaily(); SaveProgress(); return; }
        if (island!.ShopKey(key)) { FinishIslandInput(); return; }
        switch (key)
        {
            case KeyCode.Escape: case KeyCode.Back: if (!island.ClosePanel()) LeaveIsland(); break;
            case KeyCode.Left: island!.Pan(95, 0); break;
            case KeyCode.Right: island!.Pan(-95, 0); break;
            case KeyCode.Up: island!.Pan(0, 75); break;
            case KeyCode.Down: island!.Pan(0, -75); break;
            case KeyCode.Return: case KeyCode.Space: IslandClick(island!.ViewportCenter); break;
            case (KeyCode)'B': island.ToggleIslandPlanting(); SaveProgress(); break;
            case (KeyCode)'H': island.LocateResident(); break;
        }
    }
}
