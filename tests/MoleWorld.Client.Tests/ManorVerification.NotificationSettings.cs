using WindEngine.Input;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyNotificationSettings(string session)
    {
        bool reload = session == "notification-settings-reload";
        bool legacy = session == "notification-settings-legacy";
        bool oldOptions = session == "notification-settings-v1";
        byte optionBits = (byte)(oldOptions ? 1 : legacy ? 7 : 4);
        void State(byte expected, bool saved = true)
        {
            Require(NotificationMask == expected && CropMatureNotificationsEnabled == ((expected & 2) != 0) &&
                CropWitherNotificationsEnabled == ((expected & 4) != 0) && DispatchReturnNotificationsEnabled == ((expected & 8) != 0),
                $"notification flags {expected:X2} reach the scheduling interface");
            if (saved)
                Require(Storage!.UserData.Read("manor/options.bin") is [2,var flags,var mask] && flags == optionBits && mask == expected,
                    $"notification save persists mask {expected:X2} with original audio/night flags {optionBits:X2}");
        }

        Tap(new(985,724)); Tap(new(905,596));
        yield return true;
        int[] settings = session == "notification-settings" ? Capture("settings-notification-entry",64) : ReadFrame();
        CheckTitleOptions(settings,oldOptions || legacy,legacy,!oldOptions);
        MatchScreenArt(settings,"TitleNoticeBell",642,247,5);
        MatchScreenArt(settings,"TitleTools",414,261,5);
        Tap(new(770,345));
        yield return true;
        State((byte)(reload ? 1 : 15),reload);
        var screen = session == "notification-settings" ? Capture("notifications-default",64) : ReadFrame();
        MatchScreenArt(screen,reload ? "TitleWitherOff" : "TitleWitherOn",182,213,5);
        MatchScreenArt(screen,reload ? "TitleMatureOff" : "CropReady",182,360,5);
        MatchScreenArt(screen,reload ? "TitleDispatchOff" : "TitleDispatchOn",182,486,5);
        MatchScreenArt(screen,"TitleTools",670,369,5);
        if (oldOptions || legacy)
        {
            Tap(new(307,422)); State(13);
            Require(oldOptions ? !NightEffectsEnabled : Storage!.UserData.Read("manor/music.bin") is [1],
                "earlier audio and night choices survive upgrading on the first notification edit");
        }
        else if (reload)
        {
            Key(KeyCode.Down); Key(KeyCode.Return); State(3);
            yield return true;
            Capture("notifications-reloaded-mature-only",64);
        }
        else
        {
            Tap(new(220,218)); State(11);
            Key(KeyCode.Down); Key(KeyCode.Return); State(9);
            Key(KeyCode.Down); Key(KeyCode.Space); State(1);
            yield return true;
            var disabled = Capture("notifications-all-off",64);
            MatchScreenArt(disabled,"TitleWitherOff",182,213,5);
            MatchScreenArt(disabled,"TitleMatureOff",182,360,5);
            MatchScreenArt(disabled,"TitleDispatchOff",182,486,5);
            Key(KeyCode.Escape);
            yield return true;
            MatchScreenArt(ReadFrame(),"TitleNoticeBell",642,247,5);
            Key(KeyCode.Return);
            yield return true;
            MatchScreenArt(ReadFrame(),"TitleWitherOff",182,213,5);
            State(1);
        }
        Tap(new(980,42));
        yield return true;
        MatchScreenArt(ReadFrame(),"TitleNoticeBell",642,247,5);
        Tap(new(980,42));
        yield return true;
        MatchScreenArt(ReadFrame(),"TitleSettingsButton",869,555,8);
        Require(Game == null,"notification preferences operate without opening a manor");
        Console.WriteLine($"D3D11 {session} verified original controls, notification mask {NotificationMask:X2}, audio/night {optionBits:X2}, pointer and nested return.");
    }
}
