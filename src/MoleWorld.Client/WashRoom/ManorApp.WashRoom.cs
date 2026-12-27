using WindEngine.Input;
using WindEngine.Audio.Playback;
using MoleWorld.Client.WashRoom;
using MoleWorld.Client.Regions;
using WindEngine;
using WindEngine.Resources;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private WashRoomGame? washRoom;
    private MiniGameSoundBank? washAudio;
    private ResourceLease<MusicTrack>? washMusic;
    private bool washStarted, washSettled;
    private IslandEditTarget? islandWashRoom;
    internal virtual int? WashRoomRoundSeed => null;
    internal WashRoomGame? ActiveWashRoom => washRoom;

    private void OpenWashRoom(IslandEditTarget? islandRoom = null, bool practice = false)
    {
        using var data = new MemoryStream(content.Data("Washroom_data"), false);
        washRoom = WashRoomGame.Load(data, content.Arcade.Get("Washroom_sheet"), Game.WashRoomRecords, WashRoomRoundSeed);
        washRoom.IslandEntry = islandRoom.HasValue;
        washRoom.Practice = practice;
        islandWashRoom = islandRoom;
        music?.Value.Pause();
        if (Audio != null)
        {
            washAudio = new MiniGameSoundBank(Resources, null, Enumerable.Range(151, 5).Select(i => (i, $"Sound{i}"))
                .Concat(Enumerable.Range(61, 3).Select(i => (i, $"WashRoomResultSound{i}"))));
            washRoom.Sound += PlayWashRoomSound;
            washAudio.Play();
            StartWashRoomMusic("FruitSound45");
        }
        washStarted = washSettled = false;
        page = Page.WashRoom;
    }

    private void PlayWashRoomSound(int id)
    {
        if (id is 36 or 37 or 38) PlayFarmSound(id);
        else washAudio?.Effect(id);
    }

    private void StartWashRoomMusic(string? track)
    {
        washMusic?.Value.Stop();
        washMusic?.Dispose();
        washMusic = null;
        if (track == null || Audio == null) return;
        washMusic = Resources.Get<MusicTrack>(new("mole", track)).Load();
        washMusic.Value.SetVolumeLimit(.45);
        washMusic.Value.FadeIn(.02);
    }

    private void WashRoomKey(KeyCode k)
    {
        if (k is KeyCode.Escape or KeyCode.Back) washRoom!.Back();
        if (k == KeyCode.Tab) washRoom!.SelectGuideTab(!washRoom.ShowingRecords);
        if (k is KeyCode.Return or KeyCode.Space) washRoom!.Confirm();
        if (k is KeyCode.Left or (KeyCode)'A') washRoom!.SelectSide(false);
        if (k is KeyCode.Right or (KeyCode)'D') washRoom!.SelectSide(true);
    }

    private void UpdateWashRoom(double dt)
    {
        if (washRoom == null || farmAudioSuspended) return;
        if (!washStarted && washRoom.HasPlayed)
        {
            washStarted = islandWashRoom.HasValue || Game.WashRoomPending || Game.BeginWashRoom();
            if (washStarted) StartWashRoomMusic("WashRoomTheme");
            SaveProgress();
        }
        float stick = Input.Controller.ActiveGamepad.LeftStick.X;
        if (Math.Abs(stick) > .4f) washRoom.Direct(stick > 0);
        washRoom.Update(dt);
        if (!washSettled && islandWashRoom is {} target && washRoom.IsClosed)
        {
            washSettled = true;
            if (washRoom.ClearedStage > 0 && island?.FinishWashRoomRound(target, washRoom.Practice, washRoom.RewardXp,
                washRoom.RewardCoins) is {} reward)
                Game.RecordWashRoomRound(washRoom.People, reward.Xp, reward.Gold, washRoom.ClearedStage);
            SaveProgress();
        }
        else if (islandWashRoom == null && washStarted && !washSettled && (washRoom.IsResult || washRoom.IsClosed))
        {
            StartWashRoomMusic(null);
            washSettled = washRoom.IsResult
                ? Game.CompleteWashRoom(washRoom.People, washRoom.RewardXp, washRoom.RewardCoins, washRoom.ClearedStage)
                : Game.CompleteWashRoom(0, 0, 0, 0);
            SaveProgress();
        }
        if (!washRoom.IsClosed) return;
        StartWashRoomMusic(null);
        if (washAudio != null) { washRoom.Sound -= PlayWashRoomSound; washAudio.Dispose(); washAudio = null; }
        washRoom = null;
        page = islandWashRoom.HasValue ? Page.Island : Page.Manor;
        islandWashRoom = null;
        if (!MusicMuted) music?.Value.Resume();
    }
}
