using WindEngine.Input;
using WindEngine.Audio.Playback;
using WindEngine.Graphics.Drawing;
using System.Globalization;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const int RecordLeft = Width - 216, RecordTop = 100, RecordHeight = 189;
    private int recordIndex;
    private readonly ManorListScroll recordList = new(new(RecordLeft, RecordTop, 216, Height - RecordTop));
    private bool recordKeyboard, recordShortage;
    private ResidentMessageBox? recordDialog;
    internal bool InMusicHall => page == Page.MusicHall;
    internal string? PlayingVillageAsset => music?.Value.IsPlaying == true ? villageAsset : null;
    private string? villageAsset;
    private string? villageTheme;
    private int ambiencePasses;
    private double villageTrackRemaining;

    private void OpenMusicHall()
    {
        if (Game.OwnedCount(FarmGame.MusicHallId) == 0) return;
        recordIndex = 0;
        recordList.SetContentLength(FarmGame.MusicRecords.Count * RecordHeight);
        recordList.SetRows(FarmGame.MusicRecords.Count, RecordHeight, i => FarmGame.MusicRecords[i].Name, i =>
        {
            recordKeyboard = false;
            recordIndex = i;
            SelectRecord();
        });
        recordList.ScrollTo(0);
        recordKeyboard = false;
        recordDialog = null;
        PlayFarmSound(37);
        page = Page.MusicHall;
    }

    // The manor (scene 1) and the holiday island (scene 10) use different day/night defaults.
    private string VillageAsset()
    {
        if (page == Page.Title) return "ManorTheme";
        bool night = CurrentTime.ToLocalTime().Hour is < 7 or >= 19;
        if (page == Page.Island) return night ? "VillageBgm136" : "VillageBgm134";
        return Game?.CurrentRecord is > 0 and var id ? FarmGame.MusicRecords.First(r => r.Id == id).Asset
            : night ? "VillageBgm196" : "VillageBgm206";
    }

    private void PlayVillageMusic(bool restart = false)
    {
        if (MusicMuted || Audio == null) return;
        string target = VillageAsset();
        if (restart || villageTheme != target || music == null)
        {
            villageTheme = target;
            ambiencePasses = 0;
            StartVillageTrack(target, page is Page.Island or Page.Title);
        }
        else if (music.Value.IsPaused) music.Value.Resume();
    }

    private void StartVillageTrack(string asset, bool loop)
    {
        if (villageAsset != asset || music == null)
        {
            music?.Value.Stop();
            music?.Dispose();
            music = Resources.Get<MusicTrack>(new("mole", asset)).Load();
            villageAsset = asset;
            music.Value.SetVolume(.45);
        }
        music.Value.Play(loop);
        double duration = music.Value.Duration.TotalSeconds;
        villageTrackRemaining = loop ? double.PositiveInfinity : duration < .01 ? 107 : duration + 1;
    }

    private void UpdateManorAmbience(double elapsed)
    {
        if (villageTheme == null || music == null || music.Value.IsPaused || MusicMuted || farmAudioSuspended ||
            page is Page.Title or Page.Island or Page.Campaign || InIslandStory || UsesWesternShoreBackdrop ||
            fishingAudio != null || cutFruitAudio != null || boardAudio != null || divineAudio != null || washAudio != null) return;
        villageTrackRemaining -= elapsed;
        if (villageTrackRemaining > 0) return;
        // playBgFx restarts the village score on its fifth invocation.
        ambiencePasses = (ambiencePasses + 1) % 5;
        bool night = CurrentTime.ToLocalTime().Hour is < 7 or >= 19;
        StartVillageTrack(ambiencePasses == 0 ? villageTheme : night ? "ManorAmbience198" : "ManorAmbience207", false);
    }

    private void ResetManorMusic()
    {
        Game.ResetRecord();
        PlayFarmSound(37);
        PlayVillageMusic(true);
        SaveProgress();
    }

    private void SelectRecord()
    {
        var record = FarmGame.MusicRecords[recordIndex];
        if (Game.OwnsRecord(record.Id))
        {
            if (Game.ChooseRecord(record.Id, false)) { PlayVillageMusic(true); SaveProgress(); }
            return;
        }
        bool shells = record.Shells > 0;
        recordShortage = record.Coins > Game.Coins || record.Shells > Game.BonusCurrency;
        string key = recordShortage ? shells ? "NO_VIPGOLD_CONTENT" : "NO_GOLD_CONTENT" :
            shells ? "USE_VIPGOLD_BUY_MUSIC" : "USE_GOLD_BUY_MUSIC";
        string message = content.Strings("MusicHallMessages")[key].Replace("%@", record.Name)
            .Replace("%d", (shells ? record.Shells : record.Coins).ToString(CultureInfo.InvariantCulture));
        recordDialog = ResidentMessageBox.Confirm(message);
    }

    private void SettleRecordDialog(bool? answer)
    {
        if (!answer.HasValue) return;
        recordDialog = null;
        if (!answer.Value) return;
        if (recordShortage)
        {
            if (FarmGame.MusicRecords[recordIndex].Shells > 0) OpenAchievements();
            else OpenBeanExchange();
            return;
        }
        if (Game.ChooseRecord(FarmGame.MusicRecords[recordIndex].Id, true))
        {
            PlayVillageMusic(true);
            SaveProgress();
        }
        else SelectRecord();
    }

    private void CloseMusicHall() { PlayFarmSound(38); page = Page.Manor; }

    private void MusicHallKey(KeyCode key)
    {
        if (recordDialog != null) { SettleRecordDialog(recordDialog.Key(key)); return; }
        if (key is KeyCode.Escape or KeyCode.Back) { CloseMusicHall(); return; }
        if (key is KeyCode.Return or KeyCode.Space) { SelectRecord(); return; }
        if (key is not (KeyCode.Up or KeyCode.Down or KeyCode.Tab)) return;
        recordKeyboard = true;
        recordIndex = Math.Clamp(recordIndex + (key == KeyCode.Up ? -1 : 1), 0, FarmGame.MusicRecords.Count - 1);
        recordList.Reveal(recordIndex * RecordHeight, (recordIndex + 1) * RecordHeight);
    }

    private void DrawMusicHall(DrawingContext g)
    {
        DrawScene(g);
        g.SetColorizeImages(false);
        BeginManorSidePane(g, Width - 210);
        g.DrawImage(content.Picture("FieldEdge"), 800, 0);
        recordList.Draw(g, DrawMusicRecords);
        g.DrawImage(content.Picture("FieldHeader"), 814, 0);
        DrawMusicSprite(g, "MusicHallTitle", 891, 41, .8f);
        var close = content.Picture("FieldClose");
        int closeW = (int)MathF.Round(close.Width * .9f), closeH = (int)MathF.Round(close.Height * .9f);
        g.DrawImage(close, Width - 2 - closeW, 2, closeW, closeH);
        g.PopState();
        recordDialog?.Draw(g, hud, content);
    }

    private void DrawMusicSprite(DrawingContext g, string key, int cx, int cy, float scale = 1)
    {
        var img = content.Picture(key);
        int w = (int)MathF.Round(img.Width * scale), h = (int)MathF.Round(img.Height * scale);
        g.DrawImage(img, cx - w / 2, cy - h / 2, w, h);
    }

    private void DrawMusicRecords(DrawingContext g)
    {
        Color ink = new(102, 0, 0);
        for (int i = 0; i < FarmGame.MusicRecords.Count; i++)
        {
            var record = FarmGame.MusicRecords[i];
            int bottom = RecordTop + (i + 1) * RecordHeight;
            if (bottom - recordList.Offset <= RecordTop || bottom - RecordHeight - recordList.Offset >= Height) continue;
            bool owns = Game.OwnsRecord(record.Id);
            if (!owns && (record.Coins > Game.Coins || record.Shells > Game.BonusCurrency))
            { g.SetColorizeImages(true); g.SetColor(new Color(128, 128, 128)); }
            DrawMusicSprite(g, "FieldItem", RecordLeft + 111, bottom - 90);
            g.SetColorizeImages(false);
            DrawMusicSprite(g, "MusicHallDisc", RecordLeft + 111, bottom - 102);
            if (!owns) DrawMusicSprite(g, "HudMusicOff", RecordLeft + 132, bottom - 80);
            if (record.Id == Game.CurrentRecord) DrawMusicSprite(g, "HudMusic", RecordLeft + 132, bottom - 80);
            FieldLabel(g, record.Name, RecordLeft + 112, bottom - 30, ink);
            var icon = content.Picture(record.Shells > 0 ? "FieldShell" : "FieldGold");
            int w = (int)MathF.Round(icon.Width * .9f), h = (int)MathF.Round(icon.Height * .9f);
            int priceY = bottom - 155;
            g.DrawImage(icon, RecordLeft + 48 - w / 10, priceY - h / 2, w, h);
            hud.Text(g, (record.Shells > 0 ? record.Shells : record.Coins).ToString(CultureInfo.InvariantCulture),
                RecordLeft + 48 + icon.Width + 20, priceY - hud.LineHeight(16) / 2, 16, ink);
            if (recordKeyboard && i == recordIndex)
            {
                g.SetColor(ManorHud.Cream);
                g.DrawRect(RecordLeft + 30, bottom - 176, 162, 172);
            }
        }
    }
}
