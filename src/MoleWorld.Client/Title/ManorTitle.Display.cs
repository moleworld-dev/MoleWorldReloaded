using WindEngine;
using WindEngine.App;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Rendering;

namespace MoleWorld.Client;

internal enum DisplayRate : byte { Default, Fps30, Fps60, Fps120, FollowDisplay }

internal enum BackgroundQuality : byte { Auto, Low, Original }

internal sealed record DisplayOptions(DisplayRate Rate = DisplayRate.Default, bool Background = false,
    BackgroundQuality Quality = BackgroundQuality.Auto)
{
    internal static DisplayOptions? Decode(ReadOnlyMemory<byte> data) => data.Span switch
    {
        [1, <= (byte)DisplayRate.FollowDisplay and var rate, <= 1 and var background]
            => new((DisplayRate)rate, background != 0),
        [2, <= (byte)DisplayRate.FollowDisplay and var rate, <= 1 and var background, <= (byte)BackgroundQuality.Original and var quality]
            => new((DisplayRate)rate, background != 0, (BackgroundQuality)quality),
        _ => null
    };

    internal byte[] Encode() => [2, (byte)Rate, (byte)(Background ? 1 : 0), (byte)Quality];


    internal PresentationPolicy ToPolicy(PresentationPolicy startup) => startup with
    {
        Rate = Rate switch
        {
            DisplayRate.Fps30 => RenderRate.Cap(30),
            DisplayRate.Fps60 => RenderRate.Cap(60),
            DisplayRate.Fps120 => RenderRate.Cap(120),
            DisplayRate.FollowDisplay => RenderRate.FollowDisplay,
            _ => startup.Rate
        },
        Mode = Rate == DisplayRate.Default ? startup.Mode : PresentMode.Synced,
        Background = Background ? BackgroundPolicy.Limit(15) : BackgroundPolicy.Pause
    };
}

internal sealed partial class ManorTitle
{
    private static readonly Rect DisplayButton = new(396, 156, 232, 57);
    private static readonly (Control Button, string Label, DisplayRate Value)[] Rates =
    [
        (Control.DefaultRate, "系统默认", DisplayRate.Default),
        (Control.Fps30, "30 FPS", DisplayRate.Fps30),
        (Control.Fps60, "60 FPS", DisplayRate.Fps60),
        (Control.Fps120, "120 FPS", DisplayRate.Fps120),
        (Control.FollowScreen, "跟随屏幕", DisplayRate.FollowDisplay)
    ];
    private static readonly (Control Button, string Label, BackgroundQuality Value)[] Qualities =
    [
        (Control.AutoQuality, "自动选择", BackgroundQuality.Auto),
        (Control.LowQuality, "节省内存", BackgroundQuality.Low),
        (Control.FullQuality, "原始画质", BackgroundQuality.Original)
    ];
    private static readonly Control[][] DisplayRows =
    [
        [.. Rates.Select(r => r.Button)],
        [Control.PauseBackground, Control.SlowBackground],
        [.. Qualities.Select(q => q.Button)],
        [Control.Close]
    ];
    private static readonly Control[] DisplayOrder = [.. DisplayRows.SelectMany(row => row)];
    internal Control[][]? NavigationRows => screen == Screen.Display ? DisplayRows : null;
    internal DisplayOptions Display { get; set; } = new();
    internal PresentationState RateState { get; set; }
    internal bool ReducedUnderPressure { get; set; }
    private static Rect QualityButton(int index) => new(140 + 228 * index, 505, 219, 56);
    private static Rect RateButton(int index) => new(140 + 150 * index, 239, 144, 56);
    private static readonly Rect PauseButton = new(140, 372, 219, 56), SlowButton = new(368, 372, 219, 56);

    private IEnumerable<(Rect Bounds, string Label, Control Control)> DisplayButtons()
    {
        for (int i = 0; i < Rates.Length; i++)
            yield return (RateButton(i), Rates[i].Label, Rates[i].Button);
        yield return (PauseButton, "暂停绘制", Control.PauseBackground);
        yield return (SlowButton, "15 FPS", Control.SlowBackground);
        for (int i = 0; i < Qualities.Length; i++)
            yield return (QualityButton(i), Qualities[i].Label, Qualities[i].Button);
    }

    private TitleAction ChangeDisplay(Control control)
    {
        preferredControl = control;
        if (control == Control.AutoQuality) ReducedUnderPressure = false;
        Display = control switch
        {
            Control.AutoQuality or Control.LowQuality or Control.FullQuality =>
                Display with { Quality = Array.Find(Qualities, q => q.Button == control).Value },
            Control.PauseBackground or Control.SlowBackground => Display with { Background = control == Control.SlowBackground },
            _ => Display with { Rate = Array.Find(Rates, r => r.Button == control).Value }
        };
        return TitleAction.ApplyDisplay;
    }

    private void DrawDisplay(DrawingContext g, ManorHud hud)
    {
        hud.Text(g, "前台帧率", 141, 184, 27, ManorHud.Ink);
        for (int i = 0; i < Rates.Length; i++)
            DrawOption(g, hud, RateButton(i), Rates[i].Label, Display.Rate == Rates[i].Value);
        hud.Text(g, "后台绘制", 141, 317, 27, ManorHud.Ink);
        DrawOption(g, hud, PauseButton, "暂停绘制", !Display.Background);
        DrawOption(g, hud, SlowButton, "15 FPS", Display.Background);
        hud.Text(g, "背景画质", 141, 450, 27, ManorHud.Ink);
        for (int i = 0; i < Qualities.Length; i++)
            DrawOption(g, hud, QualityButton(i), Qualities[i].Label, Display.Quality == Qualities[i].Value);
        if (ReducedUnderPressure)
            hud.Wrap(g, "图形内存紧张，已降低背景画质。点自动选择可重新判断。", new(141, 571, 744, 42), 17, ManorHud.Ink);
        string message = RateState switch
        {
            PresentationState.Failed => "设备未能应用这个帧率，请选择其他档位。",
            PresentationState.Constrained => "当前帧率受到设备或系统限制。",
            _ => "实际帧率取决于设备和系统。"
        };
        hud.Wrap(g, message, new(141, 613, 744, 60), 20, ManorHud.Ink);
        hud.Wrap(g, "帧率只调整画面刷新，游戏逻辑仍以每秒 60 次更新。", new(141, 663, 744, 80), 19, ManorHud.Ink);
    }
}

public partial class ManorApp
{
    private const string DisplayKey = "manor/display.bin";
    private PresentationPolicy startupPolicy = null!;
    internal DisplayOptions DisplaySettings => title.Display;

    private void LoadDisplay()
    {
        startupPolicy = Presentation.Requested;
        var saved = Storage?.UserData.OpenSave<DisplayOptions>(DisplayKey, DisplayOptions.Decode).Read(out _);
        if (saved == null) return;
        title.Display = saved;
        ApplyBackgroundQuality();
        if (saved.Rate != DisplayRate.Default || saved.Background)
            Presentation.Request(saved.ToPolicy(startupPolicy));
    }

    private void ApplyBackgroundQuality()
    {
        // A low-memory event should not reload all backgrounds every time the budget crosses its threshold.
        // Keep the downgrade for this session until the user explicitly selects Auto again.
        title.ReducedUnderPressure = title.Display.Quality == BackgroundQuality.Auto &&
            (title.ReducedUnderPressure || Resources.MemoryPressure != GraphicsMemoryPressure.Normal);
        string? quality = title.Display.Quality switch
        {
            BackgroundQuality.Original => "original",
            BackgroundQuality.Low => "low",
            _ => title.ReducedUnderPressure ? "low" : null
        };
        if (Resources.Selection.Quality == quality) return;
        CancelPagePreparation();
        content.ReleaseBackgrounds();
        Resources.SetDisplay(Resources.Selection.Scale, quality);
    }

    private void ApplyDisplay()
    {
        ApplyBackgroundQuality();
        var policy = title.Display.ToPolicy(startupPolicy);
        if (Presentation.Requested != policy) Presentation.Request(policy);
        PlayFarmSound(36);
        try { Storage?.UserData.OpenSave<DisplayOptions>(DisplayKey, DisplayOptions.Decode).Write(title.Display.Encode()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            storageMessage = "存档写入失败，稍后重试";
        }
    }
}
