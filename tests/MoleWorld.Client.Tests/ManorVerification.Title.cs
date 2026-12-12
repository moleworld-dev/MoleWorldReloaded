using WindEngine.Graphics.Imaging;
using System.Reflection;
using MoleWorld.Client;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? TitleSession { get; init; }
    internal List<Uri> OpenedTitleLinks { get; } = [];

    private IEnumerable<bool> VerifyTitle(string session)
    {
        if (session is "language" or "language-reload")
        {
            foreach (bool frame in VerifyLanguages(session == "language-reload")) yield return frame;
            yield break;
        }
        if (session.StartsWith("notification-settings", StringComparison.Ordinal))
        {
            foreach (bool frame in VerifyNotificationSettings(session)) yield return frame;
            yield break;
        }
        bool fresh = session == "title", legacy = session == "title-legacy";
        if (fresh)
        {
            var clock = typeof(ManorApp).GetField("titleTime", BindingFlags.NonPublic | BindingFlags.Instance)!;
            double time = (double)clock.GetValue(this)!;
            base.OnUpdate(TimeSpan.FromSeconds((4.5 - time % 3) % 3));
            yield return true;
            int[] bright = Capture("title-restored");
            MatchScreenArt(bright, "TitlePlay", 319, 581, 55);
            MatchScreenArt(bright, "TitleCorner", 941, 686, 8);
            base.OnUpdate(TimeSpan.FromSeconds(1.5));
            yield return true;
            Require(Changed(bright, ReadFrame(), new(319, 581, 387, 66)) > 8000, "original title prompt fades");
            const string projectUrl = "https://github.com/moleworld-dev/MoleWorldReloaded";
            Tap(new(790, 64));
            yield return true;
            Require(Game == null && OpenedTitleLinks.Count == 1 && OpenedTitleLinks[0].AbsoluteUri == projectUrl,
                "clicking the free-game notice opens the project and keeps the cover active");
            Key(KeyCode.Tab); Key(KeyCode.Left); Key(KeyCode.Return);
            yield return true;
            Require(Game == null && OpenedTitleLinks.Count == 2 && OpenedTitleLinks[1].AbsoluteUri == projectUrl,
                "keyboard navigation reaches the same project link");
            Key(KeyCode.Escape);
        }
        Tap(new(985, 724));
        yield return true;
        if (fresh)
        {
            var menu = Capture("title-menu");
            MatchScreenArt(menu, "TitleHelpButton", 949, 534, 8);
            MatchScreenArt(menu, "TitleSettingsButton", 869, 555, 8);
            foreach (bool frame in VerifyTitleHandbook()) yield return frame;
        }
        Tap(new(905, 596));
        yield return true;
        if (fresh)
        {
            CheckTitleOptions(Capture("title-settings", 64), false, false, true);
            Tap(new(310, 475));
            yield return true;
            CheckTitleOptions(ReadFrame(), true, false, true);
            CheckTitleSave(5);
            Tap(new(310, 280));
            yield return true;
            CheckTitleOptions(Capture("title-settings-both-muted", 64), true, true, true);
            CheckTitleSave(7);
            Tap(new(310, 475));
            yield return true;
            CheckTitleOptions(ReadFrame(), false, true, true);
            CheckTitleSave(6);
            Tap(new(310, 475));
            Tap(new(310, 344));
            Require(PlayingFarmSound(36), "a real UI sound plays independently while music stays muted");
            Tap(new(758, 504));
            yield return true;
            CheckTitleOptions(Capture("title-settings-music-off-night-off", 64), true, false, false);
        }
        else if (legacy)
        {
            CheckTitleOptions(Capture("title-settings-legacy-muted", 64), true, true, true);
            Tap(new(310, 344));
            yield return true;
            CheckTitleOptions(ReadFrame(), true, false, true);
            Require(Storage!.UserData.Read("manor/music.bin") is [1], "old preference retained alongside the new options");
        }
        else
        {
            CheckTitleOptions(Capture("title-settings-muted", 64), true, false, false);
            Require(!PlayingFarmSound(36), "restart does not replay the last click");
        }
        CheckTitleSave(legacy ? (byte)5 : (byte)1);
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Require(Game == null, "title settings and handbook keep the estate closed");
        if (fresh)
        {
            Key(KeyCode.Tab); Key(KeyCode.Right); Key(KeyCode.Return);
            Key(KeyCode.Down); Key(KeyCode.Return);
            CheckTitleSave(3);
            Key(KeyCode.Return);
            CheckTitleSave(1);
            Key(KeyCode.Escape); Key(KeyCode.Escape);
        }
        if (fresh) Tap(new(120, 287)); else Key(KeyCode.Return);
        yield return true;
        Require(Game != null && (InManor || InCampaign), "original cover starts the estate");
        Console.WriteLine($"D3D11 {session}: music off, sound on, night {(legacy ? "on" : "off")}; saved flags, mixer state, original controls and entry passed.");
    }

    private void CheckTitleSave(byte expected)
    {
        Require(Storage!.UserData.Read("manor/options.bin") is [2, var flags, 15] && flags == expected,
            $"persisted settings flags {expected:X2} alongside default notifications");
    }

    private void CheckTitleOptions(int[] pixels, bool musicOff, bool soundOff, bool night)
    {
        MatchScreenArt(pixels, musicOff ? "TitleMusicOff" : "TitleMusicOn", 283, 424, 5);
        MatchScreenArt(pixels, soundOff ? "TitleSoundOff" : "TitleSoundOn", 283, 247, 5);
        if (night) MatchScreenArt(pixels, "TitleNight", 675, 490, 5, new(24, 42, 46, 46));
        else MatchScreenArt(pixels, "TitleNightOff", 675, 490, 5);
        Require(NightEffectsEnabled == night, "night effect flag matches its switch image");
        Require(Audio != null && (soundOff ? Audio.SoundVolume == 0 : Audio.SoundVolume > 0), "actual sound bus volume");
        // AudioService exposes the SFX master getter and only a setter for the music master.
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var player = typeof(AudioService).GetProperty("Music", flags)!.GetValue(Audio)!;
        double volume = (double)player.GetType().GetField("globalVolume", flags)!.GetValue(player)!;
        Require(musicOff ? volume == 0 : volume > 0, "actual music bus volume");
    }

    private IEnumerable<bool> VerifyTitleHandbook()
    {
        // Fixed coordinates and offsets of the ten in-document links in the original bundled Chinese HTML.
        (int X, int Y, int Offset)[] links = [(84,254,335), (84,272,739), (84,290,985), (84,308,1218),
            (84,326,1437), (84,344,1547), (64,362,1638), (84,380,1730), (53,398,1789), (53,416,1789)];
        for (int i = 0; i < links.Length; i++)
        {
            Tap(new(985, 574));
            yield return true;
            int[] top = i == 0 ? Capture("title-help", 64) : ReadFrame();
            if (i == 0) MatchScreenArt(top, "TitleHelpHeading", 447, 29, 8);
            MatchTitleDocument(top, 0);
            var (x, y, offset) = links[i];
            Tap(new(x, y));
            yield return true;
            int[] section = i switch { 0 => Capture("title-help-basic", 64), 9 => Capture("title-help-end", 64), _ => ReadFrame() };
            MatchTitleDocument(section, offset);
            Tap(new(975, 39));
            yield return true;
        }
        Tap(new(985, 574)); yield return true;
        var scales = Render.ScreenScales;
        void Touch(int y, InputTouchState phase) => Input.Dispatch(InputEvent.Touch(new(22,
            new InputPoint(scales.TransX + 520 * scales.ScaleRatioX, scales.TransY + y * scales.ScaleRatioY),
            default, false, phase)));
        void Swipe(int from, int to)
        {
            Touch(from, InputTouchState.Pressed);
            Touch((from + to) / 2, InputTouchState.Moved);
            Touch(to, InputTouchState.Moved);
            Touch(to, InputTouchState.Released);
        }
        Swipe(670, 300);
        yield return true;
        MatchTitleDocument(Capture("title-help-scroll", 64), 370);
        for (int i = 0; i < 5; i++) Swipe(710, 145);
        yield return true;
        MatchTitleDocument(ReadFrame(), 1789);
        for (int i = 0; i < 5; i++) Swipe(145, 710);
        yield return true;
        MatchTitleDocument(ReadFrame(), 0);
        var wheelPoint = new InputPoint(scales.TransX + 520 * scales.ScaleRatioX, scales.TransY + 400 * scales.ScaleRatioY);
        Input.Dispatch(InputEvent.Mouse(new(wheelPoint, InputButtonState.Released, InputButtonState.Released, -120)));
        yield return true;
        MatchTitleDocument(ReadFrame(), 60);
        Key(KeyCode.End);
        yield return true;
        MatchTitleDocument(ReadFrame(), 1789);
        Key(KeyCode.Home); Key(KeyCode.Tab); Key(KeyCode.Return);
        yield return true;
        MatchTitleDocument(ReadFrame(), 335);
        Tap(new(975, 39));
        yield return true;
        Console.WriteLine("D3D11 handbook: ten original links, full-width document, touch, wheel, keyboard, both boundaries and reopening passed.");
    }

    private void MatchTitleDocument(int[] screen, int scroll)
    {
        const int top = 120, viewHeight = 648, tileHeight = 768;
        int expectedInk = 0, matchingInk = 0;
        for (int tile = scroll / tileHeight; tile <= (scroll + viewHeight - 1) / tileHeight; tile++)
        {
            using var handle = Resources.Get<Image>(new("mole", "TitleHelpPage" + tile)).Load();
            var sheet = handle.Value;
            var source = new int[sheet.Width * sheet.Height];
            Render.GraphicsDriver.GetImageData(sheet, source);
            int first = Math.Max(scroll - tile * tileHeight, 0);
            int end = Math.Min(scroll + viewHeight - tile * tileHeight, sheet.Height);
            for (int y = first; y < end; y += 2)
                for (int x = 8; x < Width - 8; x += 2)
                {
                    int ink = source[y * sheet.Width + x];
                    if ((uint)ink >> 24 != 255 || Math.Min(ink & 255, Math.Min(ink >> 8 & 255, ink >> 16 & 255)) > 160) continue;
                    expectedInk++;
                    int actual = screen[(top + tile * tileHeight + y - scroll) * Width + x];
                    if ((actual & 0xffffff) == (ink & 0xffffff)) matchingInk++;
                }
        }
        Require(expectedInk > 120 && matchingInk >= expectedInk * .96,
            $"handbook text and links at source offset {scroll}: {matchingInk}/{expectedInk} ink pixels");
    }

    private void MatchScreenArt(int[] screen,string asset,int left,int top,int tolerance, Rect? atlasRegion = null, bool mirrored = false)
    {
        using var resource=Resources.Get<Image>(new("mole",asset)).Load();
        var art=resource.Value;
        var source=new int[art.Width*art.Height];
        Render.GraphicsDriver.GetImageData(art,source);
        var region = atlasRegion ?? new Rect(0, 0, art.Width, art.Height);
        int tested=0,matching=0;
        for(int y=1;y<region.Height-1;y+=2)
        for(int x=1;x<region.Width-1;x+=2)
        {
            int expected=source[(region.Y+y)*art.Width+region.X+x];
            if ((uint)expected>>24!=255) continue;
            int actual=screen[(top+y)*Width+left+(mirrored ? region.Width-1-x : x)];
            tested++;
            bool same=true;
            for(int shift=0;shift<24;shift+=8)
                same &= Math.Abs(((actual>>shift)&255)-((expected>>shift)&255))<=tolerance;
            if(same) matching++;
        }
        Require(tested>30 && matching*100>=tested*80,$"{asset} expected at {left},{top}: {matching}/{tested} source pixels");
    }
}
