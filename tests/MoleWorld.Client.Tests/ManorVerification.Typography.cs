using WindEngine.Graphics.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using MoleWorld.Client;
using StbImageWriteSharp;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool TypographySession { get; init; }

    private void VerifyTypography()
    {
        int[] sizes = [IpadUi.UserinfoFontSize, IpadUi.QuestBottomFontSize, IpadUi.StoryFontSize,
            IpadUi.QuestContentFontSize, IpadUi.QuestTopFontSize, IpadUi.LevelupFontSize];
        const string sample = "摩尔庄园";
        using var content = new ManorContent(Resources);
        using var hud = new ManorHud(Fonts, content);
        using var sheet = Render.GraphicsDriver.CreateRenderTarget(420, sizes.Length * 62);
        var g = Render.CreateGraphics(sheet);
        g.SetColor(Color.White);
        g.FillRect(0, 0, sheet.Width, sheet.Height);
        for (int i = 0; i < sizes.Length; i++)
        {
            using var direct = Fonts.Create(sizes[i]);
            g.SetColor(Color.Black);
            g.SetFont(direct);
            g.DrawString(sample, 4, i * 62 + direct.GetAscent());
            hud.Text(g, sample, 214, i * 62, sizes[i], Color.Black);
        }
        int[] pixels = new int[sheet.Width * sheet.Height];
        Render.GraphicsDriver.GetImageData(sheet, pixels);
        int InkWidth(int x, int row)
        {
            int left = x + 200, right = x - 1;
            for (int y = row * 62; y < (row + 1) * 62; y++)
                for (int col = x; col < x + 200; col++)
                    if ((pixels[y * sheet.Width + col] & 255) < 128)
                    {
                        left = Math.Min(left, col);
                        right = Math.Max(right, col);
                    }
            return right - left + 1;
        }
        var evidence = sizes.Select((em, row) =>
        {
            int direct = InkWidth(4, row), current = InkWidth(214, row);
            int advance = hud.TextWidth(sample, em);
            Require(Math.Abs(advance - 4 * em) <= 2, $"CJK advance at retail size {em}: {advance}");
            Require(current >= em * 3 && current == direct,
                $"rasterized CJK ink at retail size {em}: direct {direct}, HUD {current}");
            return new { retailEm = em, directInkWidth = direct,
                inkWidth = current, advance, lineHeight = hud.LineHeight(em) };
        }).ToArray();
        Directory.CreateDirectory(images);
        File.WriteAllText(Path.Combine(images, "ipad-font-metrics.json"),
            JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
        using var output = File.Create(Path.Combine(images, "ipad-font-metrics.png"));
        new ImageWriter().WritePng(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(),
            sheet.Width, sheet.Height, ColorComponents.RedGreenBlueAlpha, output);
        Console.WriteLine("D3D11 original iPad font units: all six retail sizes passed glyph advance and pixel width checks.");
    }
}
