using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Globalization;
using WindEngine;

namespace MoleWorld.Client.WashRoom;

public sealed partial class WashRoomGame
{
    private void DrawCounters(DrawingContext g, ManorHud hud, ManorContent content, Rect view)
    {
        // MiniBase.init and WashRoomGame.initLabels place the two counters at opposite edges.
        var digits = content.Picture("IslandDispatchDigits");
        var timer = content.Picture("WashRoomTimeLast");
        var visitor = content.Picture("IslandApartmentWorker");
        g.SetColorizeImages(false);

        int right = view.X + view.Width;
        int timerTop = view.Y + 20;
        string seconds = ((int)Elapsed).ToString(CultureInfo.InvariantCulture);
        int secondsLeft = right - 20 - seconds.Length * IpadUi.Font1Width;
        int labelRight = Math.Min(right - 90, secondsLeft - 8);
        g.DrawImage(timer, labelRight - timer.Width, timerTop);
        DrawCounterDigits(g, digits, seconds, secondsLeft, timerTop, IpadUi.Font1Width, IpadUi.Font1Height);

        int visitorX = view.X + 157;
        int visitorCenterY = view.Y + 36;
        g.DrawImage(visitor, visitorX, visitorCenterY - visitor.Height / 2);
        string count = People.ToString(CultureInfo.InvariantCulture);
        // The original count pulses at double size and returns to its atlas size in 0.3 seconds.
        float scale = 1 + countPulse / .3f;
        int width = (int)MathF.Round(IpadUi.Font1Width * scale);
        int height = (int)MathF.Round(IpadUi.Font1Height * scale);
        int countLeft = Math.Max(visitorX + visitor.Width, view.X + 255 - count.Length * width / 2);
        DrawCounterDigits(g, digits, count, countLeft, visitorCenterY - height / 2, width, height);
    }

    private static void DrawCounterDigits(DrawingContext g, Image atlas, string number, int x, int y, int width, int height)
    {
        foreach (char digit in number)
        {
            var source = new Rect((digit - '0') * IpadUi.Font1Width, 0, IpadUi.Font1Width, IpadUi.Font1Height);
            g.DrawImage(atlas, new Rect(x, y, width, height), source);
            x += width;
        }
    }
}
