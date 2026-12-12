using WindEngine.Graphics.Drawing;
using System.Numerics;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Particles.Cocos;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const string DivineGuideBookmark = "manor/divine-guide.bin";
    private double divineGuideTime;
    private ParticleSystem? divineStars;
    private ParticleRenderer? divineStarRenderer;
    private bool DivineGuideOpen => divineGuideTime > 0;

    private void OpenDivinePresentation()
    {
        var definition = content.Particle("DivineStars");
        divineStars = new ParticleSystem(definition, (uint)Random.Shared.Next(1, int.MaxValue))
            { PositionType = ParticlePositionType.Grouped };
        divineGuideTime = 0;
        if (Storage?.UserData.Read(DivineGuideBookmark) is [1]) return;
        if (Game.DivineRound == 0) divineGuideTime = 5;
        Storage?.UserData.Write(DivineGuideBookmark, [1]);
    }

    private void UpdateDivinePresentation(double seconds)
    {
        divineGuideTime = Math.Max(0, divineGuideTime - seconds);
        divineStars?.Update((float)Math.Min(seconds, .1));
    }

    private void DrawDivineStars(DrawingContext g)
    {
        if (divineStars == null) return;
        divineStarRenderer ??= new(g.Context);
        // ParticalManager's grouped emitter sits at (512, 484) in bottom-left coordinates.
        var transform = Matrix3x2.CreateScale(1, -1) * Matrix3x2.CreateTranslation(512, Height - 484);
        divineStarRenderer.Draw(g, divineStars, content.Picture("SeabedStars"), transform);
    }

    private void DrawDivineStage(DrawingContext g, IReadOnlyList<DivinePrize> prizes)
    {
        Rect view = ScreenViewport;
        g.DrawImage(content.Picture("DivineSky"), view.X, view.Y, view.Width, view.Height);
        DrawDivineStars(g);
        Center("DivineMagic", 512, 424);

        // DivineGame.setBg (3.2.0) lays out tags 101–105 by the adjacent balls' radii.
        var ball = content.Picture("DivineCrystal");
        float x = 90;
        int visible = divineClaimed || divineRevealed ? prizes.Count :
            Game.DivineBlocked ? Math.Min(prizes.Count, Game.DivineRound - 1) : Math.Max(0, prizes.Count - 1);
        for (int i = 0; i < FarmGame.DivineMaxRounds; i++)
        {
            float scale = .5f + i * .1f;
            if (i > 0) x += 15 + ball.Width * (scale - .05f);
            int size = (int)MathF.Round(ball.Width * scale);
            int center = (int)MathF.Round(x);
            g.DrawImage(ball, center - size / 2, 482 - size / 2, size, size);
            if (i < visible)
            {
                var prize = prizes[i];
                DrawDivinePrize(g, prize, center, 482, (int)MathF.Round(124 * scale));
                if (prize.Count > 1)
                {
                    string count = $"×{prize.Count}";
                    hud.Text(g, count, center - hud.TextWidth(count, 18) / 2, 482 + (int)(52 * scale), 18, DivineCream);
                }
            }
        }

        var fog = content.Picture("DivineFloorFog");
        int fogWidth = Math.Max(fog.Width, view.Width);
        g.DrawImage(fog, (Width - fogWidth) / 2, 614 - fog.Height / 2, fogWidth, fog.Height);
        Center("DivineMessageBoard", 512, 238);
        Center("DivineKula", 132, 230);
        Center("DivineInstructions", 497, 238);
        Center("DivineGrandPrizeLabel", 868, 300);
        DrawDivinePrize(g, new(14972, 1), 868, 200, 112);
        int left = ScreenControlsViewport.X;
        Center("DivineTicket", left + 44, 54);
        hud.Text(g, $"×{Game.RewardTickets}", left + 81, 39, 24, DivineCream);

        void Center(string name, int centerX, int centerY)
        {
            var image = content.Picture(name);
            g.DrawImage(image, centerX - image.Width / 2, centerY - image.Height / 2);
        }
    }

    private void DrawDivineGuide(DrawingContext g)
    {
        if (!DivineGuideOpen) return;
        ManorHud.ShadeViewport(g, new(20, 20, 20, 200));
        g.SetColorizeImages(false);
        var board = content.Picture("DivineGuideBoard");
        int left = (Width - board.Width) / 2, top = (Height - board.Height) / 2;
        g.DrawImage(board, left, top);
        void Panel(string id, int x, int y)
        {
            var label = content.Picture(id);
            g.DrawImage(label, left + x - label.Width / 2, top + board.Height - y - label.Height / 2);
        }
        Panel("DivineGuideRight", 590, 480);
        Panel("DivineGuideLeft", 320, 160);
    }
}
