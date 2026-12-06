namespace MoleWorld.Client;

[Flags]
internal enum ManorOptions : byte { None = 0, MusicOff = 1, SoundOff = 2, Night = 4 }

[Flags]
internal enum ManorNotifications : byte { Base = 1, Mature = 2, Wither = 4, Dispatch = 8, All = 15 }

public partial class ManorApp
{
    private ManorLanguage language = null!;
    private string languagePreference = "";

    private void SelectLanguage(string preference)
    {
        string culture = ManorLanguage.Match(preference.Length == 0 ? GetSystemLanguage() : preference);
        if (language.Culture != culture)
        {
            language.Select(culture);
            title.ResetHandbook();
            journal = null;
            journalView = null;
            campaign = null;
            campaignView = null;
            mainChapters = null;
            questBook = null;
            store.RefreshLanguage();
            achievements.RefreshLanguage();
            arcadeResetQuestion = null;
        }
        languagePreference = preference;
        Storage?.UserData.Write("manor/language.txt", System.Text.Encoding.UTF8.GetBytes(preference));
        shownVariant = -1;
    }

    private ManorOptions options;
    private ManorNotifications notifications = ManorNotifications.All;
    internal byte NotificationMask => (byte)notifications;
    internal bool CropMatureNotificationsEnabled => notifications.HasFlag(ManorNotifications.Mature);
    internal bool CropWitherNotificationsEnabled => notifications.HasFlag(ManorNotifications.Wither);
    internal bool DispatchReturnNotificationsEnabled => notifications.HasFlag(ManorNotifications.Dispatch);
    private double enabledSoundVolume;
    private bool MusicMuted => options.HasFlag(ManorOptions.MusicOff);
    private bool SoundMuted => options.HasFlag(ManorOptions.SoundOff);
    internal bool NightEffectsEnabled => options.HasFlag(ManorOptions.Night);

    private void LoadOptions()
    {
        var saved = Storage?.UserData.Read("manor/options.bin");
        switch (saved)
        {
            case [2, <= 7 and var bits, var mask] when mask <= 15 && (mask & 1) != 0:
                options = (ManorOptions)bits;
                notifications = (ManorNotifications)mask;
                break;
            case [1, <= 7 and var oldBits]:
                options = (ManorOptions)oldBits;
                break;
            default:
                options = ManorOptions.Night;
                if (Storage?.UserData.Read("manor/music.bin") is [1])
                    options |= ManorOptions.MusicOff | ManorOptions.SoundOff;
                break;
        }
        enabledSoundVolume = Audio?.SoundVolume ?? 0;
        ApplyAudioVolumes();
    }

    private void ApplyAudioVolumes()
    {
        if (Audio == null) return;
        Audio.SoundVolume = SoundMuted ? 0 : enabledSoundVolume;
        Audio.SetMusicVolume(MusicMuted ? 0 : 1);
    }

    private void SetOptions(ManorOptions value)
    {
        var changed = options ^ value;
        options = value;
        if (Game != null && changed.HasFlag(ManorOptions.Night))
            Game.NightEffectsEnabled = NightEffectsEnabled;
        if ((changed & (ManorOptions.MusicOff | ManorOptions.SoundOff)) != 0)
        {
            ApplyAudioVolumes();
            if (SoundMuted) farmSounds?.Pause();
            if (MusicMuted) music?.Value.Pause();
            else if (page == Page.Manor && changed.HasFlag(ManorOptions.MusicOff)) PlayVillageMusic();
        }
        SaveOptions();
    }

    private void SaveOptions() => Storage?.UserData.Write("manor/options.bin", [2, (byte)options, NotificationMask]);

    private void ToggleAllAudio()
    {
        const ManorOptions audio = ManorOptions.MusicOff | ManorOptions.SoundOff;
        SetOptions((options & audio) == audio ? options & ~audio : options | audio);
    }
}
