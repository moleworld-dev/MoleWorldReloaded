using WindEngine;
using WindEngine.App;
using WindEngine.Graphics.Drawing;

namespace MoleWorld.Client;

internal enum DisplayRate : byte { Default, Fps30, Fps60, Fps120, FollowDisplay }

internal sealed record DisplayOptions(DisplayRate Rate = DisplayRate.Default, bool Background = false)
{
    internal static DisplayOptions? Decode(ReadOnlyMemory<byte> data) =>
        data.Span is [1, <= (byte)DisplayRate.FollowDisplay and var rate, <= 1 and var background]
            ? new((DisplayRate)rate, background != 0) : null;

    internal byte[] Encode() => [1, (byte)Rate, (byte)(Background ? 1 : 0)];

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
    private static readonly Control[][] DisplayRows =
    [
        [.. Rates.Select(r => r.Button)],
        [Control.PauseBackground, Control.SlowBackground],
        [Control.Close]
    ];
    private static readonly Control[] DisplayOrder = [.. DisplayRows.SelectMany(row => row)];
    internal Control[][]? NavigationRows => screen == Screen.Display ? DisplayRows : null;
    internal DisplayOptions Display { get; set; } = new();
    internal PresentationState RateState { get; set; }
    private static Rect RateButton(int index) => new(140 + 150 * index, 239, 144, 56);
    private static readonly Rect PauseButton = new(140, 372, 219, 56), SlowButton = new(368, 372, 219, 56);

    private IEnumerable<(Rect Bounds, string Label, Control Control)> DisplayButtons()
    {
        for (int i = 0; i < Rates.Length; i++)
            yield return (RateButton(i), Rates[i].Label, Rates[i].Button);
        yield return (PauseButton, "暂停绘制", Control.PauseBackground);
        yield return (SlowButton, "15 FPS", Control.SlowBackground);
    }

    private TitleAction ChangeDisplay(Control control)
    {
        preferredControl = control;
        Display = control switch
        {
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
        if (saved.Rate != DisplayRate.Default || saved.Background)
            Presentation.Request(saved.ToPolicy(startupPolicy));
    }

    private void ApplyDisplay()
    {
        Presentation.Request(title.Display.ToPolicy(startupPolicy));
        PlayFarmSound(36);
        try { Storage?.UserData.OpenSave<DisplayOptions>(DisplayKey, DisplayOptions.Decode).Write(title.Display.Encode()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            storageMessage = "存档写入失败，稍后重试";
        }
    }
}
