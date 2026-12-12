using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const double DivineRotationSeconds = 4, DivineResultSeconds = 5;
    private const double DivinePreviewCycle = 1.4;
    private const int DivineFocusX = Width / 2, DivineFocusY = Height / 2;
    private readonly Random divinePreviewRandom = new();
    private double divineMotionStart;
    private long divinePreviewIndex;
    private DivinePrize divinePreview;
    internal bool DivineIsAnimating { get; private set; }
    internal bool DivinePrizeInCrystal => DivineIsAnimating && animationTime - divineMotionStart >= DivineRotationSeconds;

    private void AwaitDivineTouch()
    {
        divineRevealed = false;
        divineMotionStart = animationTime;
        divinePreviewIndex = 0;
        divinePreview = Game.PreviewDivinePrize(divinePreviewRandom);
    }

    private void UpdateDivine()
    {
        double elapsed = animationTime - divineMotionStart;
        if (DivineIsAnimating)
        {
            if (elapsed >= DivineResultSeconds)
            {
                DivineIsAnimating = false;
                divineRevealed = true;
            }
            return;
        }
        if (Game.DivineRound == 0 || divineRevealed || divineExitOpen) return;
        long index = (long)(elapsed / DivinePreviewCycle);
        if (index == divinePreviewIndex) return;
        divinePreviewIndex = index;
        divinePreview = Game.PreviewDivinePrize(divinePreviewRandom);
    }

    private void DrawDivineCrystalBoard(DrawingContext g)
    {
        var board = content.Picture("DivineCrystalBoard");
        g.DrawImage(board, DivineFocusX - board.Width / 2, DivineFocusY - board.Height / 2);
        var ball = content.Picture("DivineCrystal");
        double seconds = Math.Max(0, animationTime - divineMotionStart);
        double tapPulse = DivineIsAnimating ? .08 * Math.Max(0, 1 - Math.Abs(seconds - .1) / .1) : 0;
        int size = (int)Math.Round(ball.Width * (1 + tapPulse));
        g.DrawImage(ball, DivineFocusX - size / 2, DivineFocusY - size / 2, size, size);

        var glass = content.Picture("DivineCrystalCover");
        g.DrawImage(glass, DivineFocusX - glass.Width / 2, DivineFocusY - glass.Height / 2);
        // The five-second animation uses the single draw already stored by the simulation.
        if (DivinePrizeInCrystal)
            DrawDivinePrize(g, new(Game.DivineRewardId, Game.DivineRewardCount), DivineFocusX, DivineFocusY, 82);
        else if (!DivineIsAnimating)
        {
            double phase = seconds % DivinePreviewCycle;
            double opacity = Math.Clamp(Math.Min(phase / .5, (DivinePreviewCycle - phase) / .5), 0, 1);
            g.PushState();
            g.SetColorizeImages(true);
            g.SetColor(new Color(255, 255, 255, (int)Math.Round(255 * opacity)));
            DrawDivinePrize(g, divinePreview, DivineFocusX, DivineFocusY, 82);
            g.PopState();
        }
        if (DivineIsAnimating && !DivinePrizeInCrystal)
        {
            double phase = seconds % 2;
            double opacity = phase < 1 ? Math.Min(phase * 2, 1) : 2 - phase;
            var glow = content.Picture("DivineGlow");
            g.PushState();
            g.SetColorizeImages(true);
            g.SetColor(new Color(255, 255, 255, (int)Math.Round(255 * opacity)));
            g.DrawImageRotatedF(glow, DivineFocusX, DivineFocusY, seconds * Math.PI / 3, glow.Width / 2f, glow.Height / 2f);
            g.PopState();
        }
        if (DivineIsAnimating) return;
        double beat = seconds % 1.1;
        double swing = beat < .3 ? -30 * beat / .3 : beat < .6 ? -30 * (.6 - beat) / .3 : 0;
        var hand = content.Picture("DivineFinger");
        g.DrawImageRotatedF(hand, DivineFocusX + 70, DivineFocusY - 50, swing * Math.PI / 180, hand.Width / 2f, hand.Height / 2f);
    }
}
