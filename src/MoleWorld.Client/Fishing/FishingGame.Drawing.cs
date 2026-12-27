using WindEngine.Graphics.Drawing;
using WindEngine;
using MoleWorld.Simulation;

namespace MoleWorld.Client.Fishing;

public sealed partial class FishingGame
{
    private static readonly Color BackdropColor = new(14, 32, 42);

    private readonly struct Viewport(int width, int height)
    {
        public readonly float Scale = MathF.Min(width / 1024f, height / 768f);
        public float X => (width - 1024 * Scale) / 2;
        public float Y => (height - 768 * Scale) / 2;
    }

    public void Draw(DrawingContext g, int width, int height, Action<string, float, float, int, Color> drawText)
    {
        var view = new Viewport(width, height);
        if (view.Scale <= 0 || IsClosed) return;
        void Sprite(string key, float x, float y, float size = 1, bool mirror = false)
        {
            Transform2D matrix = Transform2D.Identity;
            matrix.M00 = size * view.Scale * (mirror ? -1 : 1);
            matrix.M11 = size * view.Scale;
            g.DrawImageMatrix(atlas, ref matrix, frames[key], view.X + x * view.Scale, view.Y + y * view.Scale);
        }
        void Line(float x1, float y1, float x2, float y2)
        {
            g.Color = Color.White;
            g.DrawLine((int)(view.X + x1 * view.Scale), (int)(view.Y + y1 * view.Scale),
                (int)(view.X + x2 * view.Scale), (int)(view.Y + y2 * view.Scale));
        }
        void Text(string value, float x, float y, int size, Color color) =>
            drawText(value, view.X + x * view.Scale, view.Y + y * view.Scale,
                Math.Max(1, (int)MathF.Round(view.Scale * size)), color);
        void Number(int value, int variant, float x, float y, float scale = 1, bool centered = false)
        {
            float step = frames[$"d{variant}_0"].Width * scale;
            string digits = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (centered) x -= digits.Length * step / 2;
            foreach (char digit in digits)
            {
                Sprite($"d{variant}_{digit}", x + step / 2, y, scale);
                x += step;
            }
        }
        void Hook(float x, float y)
        {
            Sprite("fish_yugou1", x, y);
            // The bait is attached at (19, 5) in the hook's bottom-left coordinate space.
            var frame = frames["fish_yugou1"];
            Sprite("fish_yugou2", x + 19 - frame.Width / 2f, y + frame.Height / 2f - 5);
        }

        var ink = new Color(102, 0, 0);
        g.PushState();
        try
        {
            g.Color = BackdropColor; g.FillRect(0, 0, width, height);
            g.ClipRect((int)view.X, (int)view.Y, (int)(view.Scale * 1024), (int)(view.Scale * 768));
            g.ColorizeImages = false;
            if (phase == Phase.Selection)
            {
                ArcadeUi?.DrawFrame(g, width, height, 5, false);
                Sprite("gameprompt", 512, 384);
                if (trophy < 0) Sprite("gameprompt_2", 512, 384);
                else
                {
                    Sprite($"fisherman_{trophy + 1}", 512, 243);
                    int n = trophy + 1;
                    for (int i = 0; i < n; i++)
                    {
                        float x = n == 1 ? 512 : n == 2 ? 400 + i * 240 : 392 + (i % 2) * 240;
                        float y = n <= 2 ? 384 : 347 + (i / 2) * 125;
                        Sprite(SpriteName(3 + i, 0), x, y, .72f);
                        Number(SpecialFishHistory[i], 1, x - 45, y + 42);
                        Sprite("kg_3", x, y + 42, .75f);
                        Number(FarmGame.FishingTrophyTarget(trophy + 1, i), 4, x + 16, y + 42);
                    }
                }
                int degree = FarmGame.EarnedFishingTrophy(SpecialFishHistory);
                for (int i = 0; i < 4; i++)
                {
                    Sprite("fish_achieve", 885, 223 + i * 90);
                    if (i >= degree) { g.ColorizeImages = true; g.Color = new Color(10,10,10,100); }
                    Sprite($"fish_trophy_{i + 1}", 895, 213 + i * 90, .8f);
                    g.ColorizeImages = false;
                }
                Sprite("menu_back", 880, 628, mirror: true);
                Sprite("play", 902, 629);
                var boat = frames["fish_boat"];
                float bx = 170 - boat.Width / 2f, by = 628 + boat.Height / 2f;
                Sprite("fish_boat", 170, 628, mirror: true);
                Sprite("fish_yugan", bx + 252, by - 134, mirror: true);
                Sprite("fish_head2", bx + 192, by - 155, mirror: true);
                Sprite("fish_hand", bx + 204, by - 89, mirror: true);
                DrawWaves(g, view, 3);
                return;
            }
            if (phase == Phase.Result)
            {
                ArcadeUi?.DrawFrame(g, width, height, 5, true, Practice);
                for (int i = 0; i < 7; i++)
                {
                    int x = i < 3 ? 305 + i * 192 : 205 + (i - 3) * 192;
                    int bottom = i < 3 ? 358 : 538;
                    Sprite("goalbanner", x + 95.5f, bottom - 67.5f);
                    Sprite(SpriteName(i, 0), x + 50, bottom - 65, i switch { 1 => .8f, 2 => .9f, _ => .6f });
                    Text("获得", x + 71, bottom - 110, 25, ink);
                    float digitHalfHeight = frames["d2_0"].Height * .4f;
                    Number(Experience[i], 2, x + (Experience[i] >= 100 ? 90 : 104), bottom - 50 - digitHalfHeight, .8f);
                    ArcadeUi?.DrawSprite(g,width,height,"xp",x + 166,bottom - 60,.8f);
                    Sprite("multiply", x + 75, bottom - 15 - frames["multiply"].Height / 2f);
                    Number(catches[i], 2, x + 115, bottom - 18 - digitHalfHeight, .8f, centered: true);
                }
                var mole = frames["ch_mole"];
                Sprite("ch_mole", 20 + mole.Width / 2f, 718 - mole.Height / 2f);
                Text("总获得", 330, 662, 32, ink);
                ArcadeUi?.DrawSprite(g,width,height,"xp",501,678);
                Number(RewardXp, 2, 530, 678);
                return;
            }

            float t = (float)clock, bob = 2 * MathF.Sin(t * 2.4f);
            Sprite("background", 512, 384);
            float drift = 10 * MathF.Sin(t * .2f);
            Sprite("fish_view_4", 475 + drift, 103);
            Sprite("fish_view_2", 858 + drift, 155);
            Sprite("fish_view_2", 294 + drift, 155);
            Sprite("fish_view_3", 460 - drift, 58);
            Sprite((int)(clock * 2) % 2 == 0 ? "sun_1" : "sun_2", 66, 75);
            DrawWaves(g, view, 1);
            Sprite("fish_view_4", 735 - drift, 47);
            Sprite("fish_view_1", 205, 175);
            DrawWaves(g, view, 2);
            float boatX = hookX - 130;
            Sprite("fish_boat", boatX, 192 + bob, mirror: true);
            Sprite(HeadFrame, boatX + 28, 143 + bob, mirror: true);
            Sprite("fish_yugan", boatX + 86, 166 + bob, mirror: true);
            Sprite("fish_hand", boatX + 38, 212 + bob, mirror: true);
            DrawWaves(g, view, 3);
            foreach (var fish in swimmers)
            {
                if (fish == caught) continue;
                string name = SpriteName(fish.Kind, fish.Frame);
                var position = fish.Position;
                var size = frames[name];
                if (fish.IsHazard)
                {
                    // The warning is a bottom-anchored child of a top-left-anchored swimmer.
                    string warning = (int)(t * 2) % 2 == 0 ? "fish_upgrade_1" : "fish_upgrade_2";
                    float center = position.X + size.Width / 2f;
                    Sprite(name, center, position.Y + size.Height / 2f, mirror: fish.Mirrored);
                    Sprite(warning, center, position.Y + size.Height * .25f - frames[warning].Height / 2f);
                }
                else
                {
                    float offset = fish.TopAligned ? size.Height * fish.Scale / 2 : 0;
                    Sprite(name, position.X, position.Y + offset, fish.Scale, mirror: fish.Mirrored);
                }
            }
            Sprite("fish_prospect", 179, 653);
            Sprite("fish_prospect_1", 877, 648);
            Sprite($"fish10_{(clock == 0 ? 0 : 1 + (int)(t * 4) % 2)}", 600, 669);
            Line(hookX, 116 + bob, hookX, hookY);
            float hookCenter = hookY + frames["fish_yugou1"].Height / 2f;
            if (phase != Phase.Snagged || clock - snaggedAt is >= .25 and < .5)
                Hook(hookX, hookCenter);
            if (caught != null)
            {
                // Rotate the suspended fish about its mouth. The swimming frame freezes on contact.
                var frame = frames[SpriteName(caught.Kind, caught.Frame)];
                Transform2D matrix = Transform2D.Identity;
                matrix.M00 = matrix.M11 = 0;
                matrix.M01 = caught.Direction * caught.Scale * view.Scale;
                matrix.M10 = caught.Scale * view.Scale;
                g.DrawImageMatrix(atlas, ref matrix, frame, view.X + hookX * view.Scale,
                    view.Y + (hookCenter + frame.Width * caught.Scale / 2) * view.Scale);
            }
            DrawCatchStars(g, view);
            if (finaleBubbles != null)
            {
                g.ColorizeImages = true;
                g.DrawMode = DrawMode.Additive;
                for (int i = 0; i < finaleBubbles.Count; i++)
                {
                    var particle = finaleBubbles.GetParticle(i);
                    g.Color = new Color(255, 255, 255, (int)(255 * Math.Clamp(particle.Color.W, 0, 1)));
                    Sprite("finale-bubble", particle.Position.X, 768 - particle.Position.Y,
                        particle.Size / frames["finale-bubble"].Width);
                }
                g.DrawMode = DrawMode.Normal;
                g.ColorizeImages = false;
            }
            if (keyboardAim && phase == Phase.Ready)
            {
                Line(aimX - 10, aimY, aimX + 10, aimY);
                Line(aimX, aimY - 10, aimX, aimY + 10);
            }
            Sprite("fishnumber", 906, 54.5f);
            Number(Weight, 1, 802, 65, .9f);
            Sprite("kg_1", 867, 65, .9f);
            Sprite("kg_3", 906, 65, .9f);
            Number(60, 4, 927, 65, .9f);
            Sprite("kg_2", 995, 65, .9f);
            for (int i = 0; i < Lives; i++) Hook(732 - i * 35, 48);
            double bannerTime = goldAppeared ? clock - goldWarningAt : clock;
            if (bannerTime < BannerDuration)
            {
                float progress = (float)(bannerTime / BannerDuration);
                float initialX = -400 + 1824 * progress;
                float bannerX = goldAppeared ? 1024 - initialX : initialX;
                Sprite("gameprompt_3", bannerX, 368);
                Text(goldAppeared ? "注意金鱼要出现咯！" : "小心螃蟹和龙虾哦！", bannerX - 151, 367, 23, new Color(255, 0, 0));
            }
            if (!paused) Sprite("mg_buttonpause", 37.5f, 37.5f);
            else
            {
                g.Color = ArcadeBackdrop.PauseShade;
                g.FillRect((int)view.X,(int)view.Y,(int)(1024 * view.Scale),(int)(768 * view.Scale));
                Sprite("messageboxback", 504, 384);
                Sprite("pause1", 504, 344);
                Sprite("buttoncontinue1", 432, 459, showPauseFocus && !exitSelected ? 1.08f : 1);
                Sprite("buttonexit1", 592, 459, showPauseFocus && exitSelected ? 1.08f : 1);
            }
        }
        finally { g.PopState(); }
    }

    internal void DrawSurround(DrawingContext g, Rect viewport)
    {
        if (IsClosed) return;
        ArcadeBackdrop.Fill(g, viewport, BackdropColor);
        if (IsChoosing || IsResult) ArcadeUi?.DrawSurround(g, viewport, 5, IsResult);
        else ArcadeBackdrop.Extend(g, atlas, frames["background"], new(0, 0, 1024, 768), viewport);

        int right = viewport.X + viewport.Width;
        if (!IsResult && (viewport.X < 0 || right > 1024))
        {
            g.PushState();
            try
            {
                g.ColorizeImages = false;
                var view = new Viewport(1024, 768);
                for (int layer = IsChoosing ? 3 : 1; layer <= 3; layer++)
                    DrawWaves(g, view, layer, viewport.X, right);
            }
            finally { g.PopState(); }
        }
        if (paused) ArcadeBackdrop.Fill(g, viewport, ArcadeBackdrop.PauseShade);
    }

    private void DrawWaves(DrawingContext g, Viewport view, int layer, int left = 0, int right = 1024)
    {
        var wave = frames[$"wave_{layer}"];
        float t = (float)clock;
        var (y, offset) = layer switch
        {
            1 => (233f, 7 * MathF.Sin(t * .7f)),
            2 => (264f, 5 * MathF.Sin(t * .8f)),
            _ when IsChoosing => (768 - wave.Height / 2f, 0f),
            _ => (292 + 2 * MathF.Sin(t * 2.4f), 4 * MathF.Sin(t * .9f))
        };
        var matrix = Transform2D.Identity;
        matrix.M00 = matrix.M11 = view.Scale;
        float start = MathF.Floor((left - offset) / wave.Width) * wave.Width + offset;
        for (float x = start; x < right; x += wave.Width)
            g.DrawImageMatrix(atlas, ref matrix, wave, view.X + (x + wave.Width / 2f) * view.Scale, view.Y + y * view.Scale);
    }
}
