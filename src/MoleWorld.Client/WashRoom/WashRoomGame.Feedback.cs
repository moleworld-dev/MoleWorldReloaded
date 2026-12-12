using WindEngine.Graphics.Drawing;
using WindEngine;

namespace MoleWorld.Client.WashRoom;

public sealed partial class WashRoomGame
{
    private static float BeachX(float x, Rect view)
    {
        // Keep each building at its window edge and the commander at the fork.
        float leftWeight = Math.Clamp((408 - x) / 108, 0, 1);
        float rightWeight = Math.Clamp((x - 616) / 108, 0, 1);
        return x + view.X * leftWeight + (view.X + view.Width - 1024) * rightWeight;
    }

    private void DrawBeach(DrawingContext g, Rect view)
    {
        Rect bg = frames["bg"];
        if (view.Width == bg.Width)
        {
            g.DrawImage(atlas, new Rect(0, 0, bg.Width, bg.Height), bg);
            return;
        }
        // Only the beach between each building and the fork can stretch.
        ReadOnlySpan<int> cuts = [0, 300, 408, 616, 724, 1024];
        for (int i = 1; i < cuts.Length; i++)
        {
            int start = cuts[i - 1], end = cuts[i];
            int x = (int)BeachX(start, view), width = (int)BeachX(end, view) - x;
            g.DrawImage(atlas, new Rect(x, 0, width, bg.Height), new Rect(bg.X + start, bg.Y, end - start, bg.Height));
        }
    }

    private void DrawBoats(DrawingContext g, Rect view)
    {
        var boat = frames["sailingBoart"];
        float span = view.Width + 2 * boat.Width;
        foreach (var start in boats)
        {
            float x = start.X * view.Width;
            if (x > view.Width + boat.Width) x = -boat.Width;
            float traveled = (float)((Elapsed * .2 * boat.Width) % span);
            x = (x + boat.Width + traveled) % span - boat.Width;
            Sprite(g, "sailingBoart", view.X + x, view.Y + view.Height * start.Y - .4f * boat.Height, flip: true);
        }
    }

    private void DrawDoorFace(DrawingContext g, Rect view)
    {
        string face = secondFace ? "face2" : "face1";
        float age = .75f - feedbackTime;
        float distance = frames[face].Width * .5f * Math.Min(1, age / .5f);
        float x = feedbackRight ? BeachX(744, view) - distance : BeachX(280, view) + distance;
        int alpha = (int)(100 + 155 * Math.Clamp(feedbackTime / .25f, 0, 1));
        g.PushState();
        g.SetColorizeImages(true);
        g.SetColor(new Color(255, 255, 255, alpha));
        Sprite(g, face, x, 338, flip: feedbackRight);
        g.PopState();
    }

    private void DrawMistake(DrawingContext g, Rect view, float age)
    {
        string visitor = failedAtRight ? "boyfly" : "girlfly";
        float progress = Math.Min(age / .5f, 1);
        float startX = BeachX(failedAtRight ? 960 : 80, view);
        float endX = failedAtRight ? view.X : view.X + view.Width;
        // CCRotateTo receives 3600 degrees and subtracts one turn in startWithTarget.
        Sprite(g, visitor, startX + (endX - startX) * progress, 398 - frames[visitor].Height * .5f,
            clockwise: 3240 * progress);
        float commanderHeight = frames["finishCommander"].Height;
        float drop = -0.4f + 0.3f * Math.Min(age / 1.5f, 1);
        Sprite(g, "sweat", 512, 691.2f + commanderHeight * drop);
    }

    private static float ShakeOffset(float age)
    {
        // Four CCMoveTo actions on the game layer, measured from its original position.
        if (age <= .5f) return 0;
        if (age <= .55f) return 10 * ((age - .5f) / .05f);
        if (age <= .61f) return 10 - 25 * ((age - .55f) / .06f);
        if (age <= .66f) return -15 + 25 * ((age - .61f) / .05f);
        if (age <= .71f) return 10 - 15 * ((age - .66f) / .05f);
        return -5;
    }
}
