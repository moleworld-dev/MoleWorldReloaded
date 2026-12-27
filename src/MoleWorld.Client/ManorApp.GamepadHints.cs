using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Input;
using WindEngine.UI.Input;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private static readonly GamepadHint[] ConfirmHints =
        [new(GamepadGlyph.Confirm, "确认"), new(GamepadGlyph.Back, "返回")];
    private static readonly GamepadHint[] PagingHints =
        [.. ConfirmHints, new(GamepadGlyph.LeftShoulder, "翻页", GamepadGlyph.RightShoulder)];
    private static readonly GamepadHint[] ClaimHints =
        [new(GamepadGlyph.Confirm, "领取"), new(GamepadGlyph.Back, "返回")];

    private DeviceImage? padSymbols;
    private InputGamePadType symbolType;

    // WindEngine's hint renderer takes a 6 by 5 sheet, indexed by logical GamepadGlyph.
    // Keep only the active controller's four symbols, generated using the installed UI font.
    private DeviceImage PadSymbols(InputGamePadType type)
    {
        if (padSymbols is { IsDisposed: false } && type == symbolType) return padSymbols;
        padSymbols?.Dispose();
        symbolType = type;
        const int cell = 32;
        padSymbols = Render.GraphicsDriver.CreateRenderTarget(6 * cell, 5 * cell);
        using var layer = Render.BorrowGraphics(padSymbols);
        var g = layer.Graphics;
        g.Clear(Color.Transparent);
        var (accept, back, left, right) = type switch
        {
            InputGamePadType.PlayStation => ("×", "○", "L1", "R1"),
            InputGamePadType.JoyConLeft => ("↓", "←", "SL", "SR"),
            InputGamePadType.JoyConRight => ("X", "A", "SL", "SR"),
            InputGamePadType.Switch => ("A", "B", "L", "R"),
            _ => ("A", "B", "LB", "RB")
        };
        void Symbol(GamepadGlyph glyph, string label, Color fill, bool shoulder = false)
        {
            int x = (int)glyph % 6 * cell, y = (int)glyph / 6 * cell;
            int inset = shoulder ? 4 : 1;
            int size = label.Length == 1 ? 21 : 15;
            using (g.PushMask(Mask.RoundedRectangle(new(0, 0, 30, cell - inset * 2), shoulder ? 5 : 15), x + 1, y + inset))
            {
                g.Color = fill;
                g.FillRect(x, y, cell, cell);
            }
            hud.LiteralText(g, label, x + (cell - hud.Font(size).StringWidth(label)) * .5f,
                y + (cell - hud.LineHeight(size)) * .5f, size, Color.White);
        }
        Symbol(GamepadGlyph.Confirm, accept, new(37, 139, 86));
        Symbol(GamepadGlyph.Back, back, new(197, 61, 46));
        Symbol(GamepadGlyph.LeftShoulder, left, new(86, 103, 127), true);
        Symbol(GamepadGlyph.RightShoulder, right, new(86, 103, 127), true);
        return padSymbols;
    }

    private void DrawMenuHints(DrawingContext g)
    {
        if (!UI.GamepadHintsVisible) return;
        var hints = ConfirmHints;
        int top;
        Rect safe = ScreenControlsViewport;
        switch (page)
        {
            case Page.Shop when store.CanShowHints:
                if (store.CanPage) hints = PagingHints;
                top = safe.Y + 174;
                break;
            case Page.FreeShells:
                hints = ClaimHints;
                top = safe.Y + safe.Height - 34;
                break;
            case Page.Games:
                hints = PagingHints;
                top = 712;
                break;
            case Page.Title when title.UsesNativeNavigation && !title.ShowsCover:
                top = 712;
                break;
            default:
                return;
        }

        const int size = 17;
        int width = -14;
        foreach (var hint in hints)
            width += (hint.SecondGlyph.HasValue ? 52 : 26) + 4 + hud.TextWidth(hint.TextKey!, size) + 14;
        int x = safe.X + (safe.Width - width) / 2;
        var services = UI.Services;
        var previousFont = services.HintFont;
        var previousSymbols = services.GamepadButtons;
        try
        {
            services.HintFont = hud.Font(size);
            services.GamepadButtons = PadSymbols;
            ManorHud.Panel(g, new(x - 10, top - 3, width + 20, 32), ManorHud.Brown, ManorHud.Ink);
            UI.DrawGamepadHintStrip(g, hints, new(x, top, width + 6, 28));
        }
        finally
        {
            services.HintFont = previousFont;
            services.GamepadButtons = previousSymbols;
        }
    }
}
