using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine;

namespace MoleWorld.Client;

internal enum TitleAction { None, ApplyDisplay, Enter, OpenProject, Music, Sound, Night, OpenNotifications, CloseNotifications, Wither, Mature, Dispatch, SystemLanguage, Simplified, Traditional, English }

internal sealed partial class ManorTitle(ManorContent content)
{
    private const string ProjectAddress = "github.com/moleworld-dev/MoleWorldReloaded";
    private const string ProjectLabel = "本游戏免费 · GitHub";
    internal static readonly Uri ProjectUrl = new("https://" + ProjectAddress);
    private enum Screen { Cover, Menu, Help, Settings, Notifications, Display }
    internal enum Control { Display, DefaultRate, Fps30, Fps60, Fps120, FollowScreen, PauseBackground, SlowBackground, AutoQuality, LowQuality, FullQuality, Enter, Corner, Help, Settings, OpenProject, Close, Music, Sound, Night, Notifications, Wither, Mature, Dispatch, SystemLanguage, Simplified, Traditional, English }
    private Screen screen;
    internal int PointerPage => (int)screen;
    private Control preferredControl;
    internal Control PreferredControl => preferredControl;
    internal bool UsesNativeNavigation => screen is Screen.Menu or Screen.Settings or Screen.Notifications or Screen.Display;
    private TitleHandbook? handbook;
    internal void ResetHandbook() => handbook = null;
    internal TitleHandbook? ActiveHandbook => screen == Screen.Help ? handbook : null;
    internal bool ShowsCover => screen is Screen.Cover or Screen.Menu;
    internal Rect Viewport { get; set; } = new(0, 0, ManorApp.Width, ManorApp.Height);
    internal Rect SafeViewport { get; set; } = new(0, 0, ManorApp.Width, ManorApp.Height);
    private Rect BottomRight(int rightInset, int bottomInset, int width, int height)
        => new(SafeViewport.X + SafeViewport.Width - rightInset - width,
            SafeViewport.Y + SafeViewport.Height - bottomInset - height, width, height);
    private Rect Corner => BottomRight(0, 0, 83, 82);
    private Rect Help => BottomRight(0, 159, 75, 75);
    private Rect Settings => BottomRight(80, 138, 75, 75);
    private Rect ProjectLink => new(SafeViewport.X + SafeViewport.Width - 374, SafeViewport.Y + 32, 354, 62);
    private static readonly Rect Close = new(945,10,69,69);
    private static readonly Rect Music = new(140,459,231,81);
    private static readonly Rect Sound = new(140,305,231,81), Night = new(651,448,234,103);
    private static readonly Rect Notice = new(652,305,231,81);
    private sealed record NotificationRow(Rect Bounds, string Label, string Enabled, string Disabled, ManorNotifications Mask, Control Control);
    private static readonly NotificationRow[] Rows =
    [
        new(new(192,228,231,81),"TitleWither","TitleWitherOn","TitleWitherOff",ManorNotifications.Wither,Control.Wither),
        new(new(192,382,231,81),"TitleMature","CropReady","TitleMatureOff",ManorNotifications.Mature,Control.Mature),
        new(new(192,536,231,81),"TitleDispatch","TitleDispatchOn","TitleDispatchOff",ManorNotifications.Dispatch,Control.Dispatch)
    ];
    private static readonly Control[] CoverOrder = [Control.Enter], MenuOrder = [Control.Help, Control.Settings, Control.Corner, Control.OpenProject];
    private static readonly (Control Button, string Tag, string Label)[] Languages =
        [(Control.SystemLanguage, "", "跟随系统"), (Control.Simplified, "zh-Hans", "简体中文"),
         (Control.Traditional, "zh-Hant", "繁體中文"), (Control.English, "en", "English")];
    private static Rect LanguageButton(int index) => new(217 + 150 * index, 624, 140, 50);
    private static readonly Control[] SettingsOrder = [Control.Music, Control.Sound, Control.Night, Control.Notifications,
        .. Languages.Select(l => l.Button), Control.Display, Control.Close];
    private static readonly Control[] NotificationOrder = [.. Rows.Select(row => row.Control), Control.Close];
    internal IReadOnlyList<Control> NavigationOrder => screen switch
    {
        Screen.Cover => CoverOrder, Screen.Menu => MenuOrder, Screen.Settings => SettingsOrder,
        Screen.Notifications => NotificationOrder, Screen.Display => DisplayOrder, _ => []
    };

    private Mask? closeMask;
    private readonly Dictionary<(int, int), Mask> optionMasks = [];

    internal Mask? ControlMask(Control action, Rect bounds)
    {
        if (action == Control.Close)
            return closeMask ??= Mask.Image(content.Picture("TitleClose"), new(0, 0, Close.Width, Close.Height));
        if (screen == Screen.Display || action is Control.Display or Control.SystemLanguage or Control.Simplified
            or Control.Traditional or Control.English) return OptionMask(bounds);
        return null;
    }

    private Mask OptionMask(Rect r)
    {
        var key = (r.Width, r.Height);
        if (!optionMasks.TryGetValue(key, out var mask))
            optionMasks.Add(key, mask = Mask.RoundedRectangle(new(0, 0, r.Width, r.Height), 10));
        return mask;
    }

    private void DrawOption(DrawingContext g, ManorHud hud, Rect r, string label, bool selected = false, bool literal = false)
    {
        var shape = OptionMask(r);
        using (g.PushMask(shape, r.X, r.Y + 3))
        {
            g.Color = new Color(75, 44, 27, 130);
            g.FillRect(r.X, r.Y + 3, r.Width, r.Height);
        }
        using (g.PushMask(shape, r.X, r.Y))
        {
            g.Color = ManorHud.Brown;
            g.FillRect(r.X, r.Y, r.Width, r.Height);
            using (g.PushMask(shape, r.X + 2, r.Y + 2, (r.Width - 4f) / r.Width, (r.Height - 4f) / r.Height))
            {
                g.Color = selected ? ManorHud.Orange : ManorHud.Cream;
                g.FillRect(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
            }
            hud.ButtonLabel(g, r, label, literal);
        }
    }

    private Rect IconBounds(Rect row, string id)
    {
        var image = content.Picture(id);
        return new(row.X-10,row.Y+row.Height-3-image.Height,image.Width,image.Height);
    }

    private TitleAction CloseNotifications()
    {
        screen = Screen.Settings;
        preferredControl = Control.Notifications;
        return TitleAction.CloseNotifications;
    }

    internal IEnumerable<(Rect Bounds, string Label, Control Control)> PointerButtons()
    {
        if (screen is Screen.Cover or Screen.Menu)
        {
            yield return (SafeViewport, "进入庄园", Control.Enter);
            yield return (Corner, "标题菜单", Control.Corner);
            yield return (ProjectLink, ProjectLabel, Control.OpenProject);
            if (screen == Screen.Menu)
            {
                yield return (Help, "帮助", Control.Help);
                yield return (Settings, "设置", Control.Settings);
            }
            yield break;
        }
        yield return (Close, "返回", Control.Close);
        if (screen == Screen.Display)
        {
            foreach (var button in DisplayButtons()) yield return button;
        }
        else if (screen == Screen.Notifications)
        {
            foreach (var row in Rows)
            {
                var label = row.Control switch { Control.Wither => "枯萎提醒", Control.Mature => "成熟提醒", _ => "派遣提醒" };
                yield return (row.Bounds, label, row.Control);
                yield return (IconBounds(row.Bounds, row.Enabled), label, row.Control);
            }
        }
        else if (screen == Screen.Settings)
        {
            for (int i = 0; i < Languages.Length; i++)
                yield return (LanguageButton(i), Languages[i].Label, Languages[i].Button);
            yield return (DisplayButton, "画面设置", Control.Display);
            yield return (Music, "音乐", Control.Music);
            yield return (new(283,424,100,113), "音乐", Control.Music);
            yield return (Sound, "音效", Control.Sound);
            yield return (new(283,247,100,136), "音效", Control.Sound);
            yield return (Night, "夜景", Control.Night);
            yield return (Notice, "通知", Control.Notifications);
            yield return (IconBounds(Notice, "TitleNoticeBell"), "通知", Control.Notifications);
        }
    }

    internal TitleAction Activate(Control control)
    {
        switch (control)
        {
            case Control.SystemLanguage: preferredControl = control; return TitleAction.SystemLanguage;
            case Control.Simplified: preferredControl = control; return TitleAction.Simplified;
            case Control.Traditional: preferredControl = control; return TitleAction.Traditional;
            case Control.English: preferredControl = control; return TitleAction.English;
            case Control.Enter: return TitleAction.Enter;
            case Control.OpenProject: return TitleAction.OpenProject;
            case Control.Corner:
                screen = screen == Screen.Menu ? Screen.Cover : Screen.Menu;
                preferredControl = screen == Screen.Cover ? Control.Enter : Control.Help;
                break;
            case Control.Help:
                handbook ??= new(content);
                handbook.Reset();
                screen = Screen.Help;
                break;
            case Control.Settings: screen = Screen.Settings; preferredControl = Control.Music; break;
            case Control.Display:
                screen = Screen.Display;
                preferredControl = Array.Find(Rates, r => r.Value == Display.Rate).Button;
                break;
            case Control.DefaultRate or Control.Fps30 or Control.Fps60 or Control.Fps120 or Control.FollowScreen
                or Control.PauseBackground or Control.SlowBackground
            or Control.AutoQuality or Control.LowQuality or Control.FullQuality:
                return ChangeDisplay(control);
            case Control.Close:
                if (screen == Screen.Display)
                {
                    screen = Screen.Settings;
                    preferredControl = Control.Display;
                    break;
                }
                if (screen == Screen.Notifications) return CloseNotifications();
                preferredControl = screen == Screen.Settings ? Control.Settings : Control.Help;
                screen = Screen.Menu;
                break;
            case Control.Notifications:
                screen = Screen.Notifications;
                preferredControl = Control.Wither;
                return TitleAction.OpenNotifications;
            case Control.Music: return TitleAction.Music;
            case Control.Sound: return TitleAction.Sound;
            case Control.Night: return TitleAction.Night;
            case Control.Wither: return TitleAction.Wither;
            case Control.Mature: return TitleAction.Mature;
            case Control.Dispatch: return TitleAction.Dispatch;
        }
        return TitleAction.None;
    }

    internal TitleAction Key(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (screen == Screen.Notifications) return CloseNotifications();
            if (screen is Screen.Help or Screen.Settings or Screen.Display) return Activate(Control.Close);
            if (screen == Screen.Menu) return Activate(Control.Corner);
        }
        if (ActiveHandbook?.Key(key) == true) return TitleAction.None;
        if (screen == Screen.Cover && key is KeyCode.Tab or KeyCode.Left or KeyCode.Right or KeyCode.Down or KeyCode.Up)
            return Activate(Control.Corner);
        if (screen == Screen.Help && key is KeyCode.Return or KeyCode.Space)
            return Activate(Control.Close);
        return TitleAction.None;
    }

    internal void Draw(DrawingContext g, double time, ManorOptions options, ManorNotifications notifications, ManorHud hud, string preference)
    {
        g.ColorizeImages = false;
        void Picture(string name,int x,int y) => g.DrawImage(content.Picture(name),x,y);
        if (screen is Screen.Help or Screen.Settings or Screen.Notifications or Screen.Display)
        {
            bool help = screen == Screen.Help;
            g.Color = help ? new Color(239,170,66) : new Color(240,181,89);
            g.FillRect(0,0,1024,768);
            Picture("TitleBar",0,0);
            Picture(help ? "TitleHelpHeading" : "TitleSettingsHeading",447,help ? 29 : 28);
            Picture("TitleClose",Close.X,Close.Y);
            if (help)
            {
                handbook!.Draw(g, content);
            }
            else if (screen == Screen.Display) DrawDisplay(g, hud);
            else if (screen == Screen.Notifications)
            {
                Picture("TitleTools",670,369);
                foreach (var row in Rows)
                {
                    Picture(row.Label,row.Bounds.X,row.Bounds.Y);
                    string id = notifications.HasFlag(row.Mask) ? row.Enabled : row.Disabled;
                    var icon = IconBounds(row.Bounds,id);
                    Picture(id,icon.X,icon.Y);
                }
            }
            else
            {
                DrawOption(g, hud, DisplayButton, "画面设置");
                Picture("TitleTools",414,261);
                Picture("TitleMusic",Music.X,Music.Y);
                Picture(options.HasFlag(ManorOptions.MusicOff) ? "TitleMusicOff" : "TitleMusicOn", Music.X+143, Music.Y+81-3-113);
                Picture("TitleSound",Sound.X,Sound.Y);
                Picture(options.HasFlag(ManorOptions.SoundOff) ? "TitleSoundOff" : "TitleSoundOn", Sound.X+143, Sound.Y+81-3-136);
                Picture("TitleNight",Night.X,Night.Y);
                if (!options.HasFlag(ManorOptions.Night)) Picture("TitleNightOff",Night.X+47-23,Night.Y+103-38-23);
                Picture("TitleNightLabel",Night.X+156-57,Night.Y+103-36-16);
                Picture("TitleNotice",Notice.X,Notice.Y);
                var bell = IconBounds(Notice,"TitleNoticeBell");
                Picture("TitleNoticeBell",bell.X,bell.Y);
                for (int i = 0; i < Languages.Length; i++)
                {
                    var choice = Languages[i];
                    DrawOption(g, hud, LanguageButton(i), choice.Tag.Length == 0 ? content.Text(choice.Label) : choice.Label,
                        choice.Tag == preference, literal: true);
                }
            }
            return;
        }
        g.DrawImage(content.Picture("TitleScreen"), Viewport.X, Viewport.Y, Viewport.Width, Viewport.Height);
        int alpha=(int)Math.Round(255*(1-Math.Abs(time%3-1.5)/1.5));
        g.Color = new Color(255,255,255,alpha);
        g.ColorizeImages = true;
        Picture("TitlePlay",319,581);
        g.ColorizeImages = false;
        var project = ProjectLink;
        ManorHud.Panel(g, project, new Color(111, 195, 224), new Color(17, 52, 80, 244));
        hud.Text(g, ProjectLabel, project.X + 14, project.Y + 8, 21, Color.White);
        hud.LiteralText(g, ProjectAddress, project.X + 14, project.Y + 36, 14, new Color(199, 235, 250));
        Picture(screen == Screen.Menu ? "TitleCornerOpen" : "TitleCorner",Corner.X,Corner.Y);
        if (screen == Screen.Menu)
        {
            Picture("TitleHelpButton",Help.X,Help.Y);
            Picture("TitleSettingsButton",Settings.X,Settings.Y);
        }
        var numbers = content.Picture("HudNumbers");
        const string version = "v550";
        for (int i=0;i<version.Length;i++)
        {
            int glyph=version[i]-32;
            g.DrawImage(numbers,new Rect(SafeViewport.X+SafeViewport.Width-66+i*16,SafeViewport.Y+2,16,20),new Rect(glyph%16*16,glyph/16*20,16,20));
        }

    }
}

public partial class ManorApp
{
    private void ApplyTitleAction(TitleAction action, bool enabled = false)
    {
        if (action is TitleAction.Enter or TitleAction.OpenNotifications)
            _ = Notifications.RequestPermissionAsync();
        if (action == TitleAction.ApplyDisplay) ApplyDisplay();
        else if (action == TitleAction.Enter) EnterManor();
        else if (action == TitleAction.OpenProject) _ = OpenProjectPageAsync();
        else if (action is TitleAction.SystemLanguage or TitleAction.English or TitleAction.Traditional or TitleAction.Simplified)
            SelectLanguage(action switch { TitleAction.English => "en", TitleAction.Traditional => "zh-Hant",
                TitleAction.Simplified => "zh-Hans", _ => "" });
        else if (action is TitleAction.OpenNotifications or TitleAction.CloseNotifications)
            PlayFarmSound(action == TitleAction.OpenNotifications ? 37 : 38);
        else if (action is TitleAction.Wither or TitleAction.Mature or TitleAction.Dispatch)
        {
            var mask = action switch
            {
                TitleAction.Wither => ManorNotifications.Wither,
                TitleAction.Mature => ManorNotifications.Mature,
                _ => ManorNotifications.Dispatch
            };
            notifications = enabled ? notifications | mask : notifications & ~mask;
            SaveOptions();
            PlayFarmSound(36);
        }
        else if (action is TitleAction.Music or TitleAction.Sound or TitleAction.Night)
        {
            var option = action switch
            {
                TitleAction.Music => ManorOptions.MusicOff,
                TitleAction.Sound => ManorOptions.SoundOff,
                _ => ManorOptions.Night
            };
            bool setFlag = action == TitleAction.Night ? enabled : !enabled;
            SetOptions(setFlag ? options | option : options & ~option);
            PlayFarmSound(36);
        }
    }

    private async Task OpenProjectPageAsync()
    {
        try { await Interaction.OpenUrlAsync(ManorTitle.ProjectUrl); }
        catch (Exception error) { Console.Error.WriteLine($"Could not open the project page: {error.Message}"); }
    }
}
