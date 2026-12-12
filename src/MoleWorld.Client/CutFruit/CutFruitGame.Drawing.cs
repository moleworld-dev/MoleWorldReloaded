using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.CutFruit;

public sealed partial class CutFruitGame
{
    private static readonly Color BackdropColor = new(53, 34, 25);
    private static readonly string[][] Burst = Enumerable.Range(1, 8)
        .Select(i => Enumerable.Range(1, 4).Select(f => $"fruit{i}_2_{f}").ToArray()).ToArray();
    private static readonly string[][] Halves = Enumerable.Range(1, 8)
        .Select(i => new[] { $"fruit{i}_3", $"fruit{i}_4" }).ToArray();
    private static readonly string[] Explosion = Enumerable.Range(1, 5).Select(i => $"bombblast{i}").ToArray();

    public void Draw(DrawingContext g, int width, int height, Action<string, float, float, int, Color> drawText)
    {
        float s = Math.Min(width / 1024f, height / 768f);
        if (s <= 0 || IsClosed) return;
        float left = (width - s * 1024) / 2, top = (height - s * 768) / 2;
        g.PushState();
        try
        {
            g.SetColor(BackdropColor);
            g.FillRect(0, 0, width, height);
            g.ClipRect(left, top, 1024 * s, 768 * s);
            g.SetColorizeImages(false);
            if (phase == Phase.Select)
            {
                ArcadeUi?.Choose(g,width,height,1,manorLevel,selected,Requirements,gallery,drawText);
                return;
            }
            if (IsResult)
            {
                var stage = Stages[selected];
                int badge = FarmGame.CutFruitResultBadge(HitCount, stage.Bronze, stage.Silver);
                ArcadeUi?.Result(g, width, height, 1, Practice, badge, RewardXp, RewardCoins, clock - resultStartedAt, drawText);
                return;
            }
            var background=frames["background"];
            for (int i=0;i<2;i++)
            {
                var transform=Transform2D.Identity;
                transform.M00=transform.M11=i==0?s:-s;
                g.DrawImageMatrix(atlas,ref transform,background,left+512*s,top+(192+i*384)*s);
            }
            DrawRound(g,left,top,s,drawText);
            ArcadeUi?.DrawPause(g,width,height,IsPaused,controls.PauseFocus);
        }
        finally { g.PopState(); }
    }

    internal void DrawSurround(DrawingContext g, Rect viewport)
    {
        if (IsClosed) return;
        ArcadeBackdrop.Fill(g, viewport, BackdropColor);
        if (IsChoosing || IsResult)
        {
            ArcadeUi?.DrawSurround(g, viewport, 1, IsResult);
            return;
        }

        var background = frames["background"];
        ArcadeBackdrop.Extend(g, atlas, background, new(0, 0, 1024, 384), viewport);
        ArcadeBackdrop.Extend(g, atlas, background, new(0, 384, 1024, 384), viewport, rotated: true);
        if (IsPaused && ArcadeUi != null) ArcadeBackdrop.Fill(g, viewport, ArcadeBackdrop.PauseShade);
    }
}
