using System.Diagnostics;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Graphics.Drawing;

namespace MoleWorld.Client.Tasks;

internal sealed partial class SpringPoemView
{
    // All positions are relative to the music sheet's bottom-left anchor.
    // The visible note itself and its purchase button have separate hit areas.
    private readonly record struct Note(double X, double Y, double ButtonX, double ButtonY)
    {
        private static int Left(double x) => 133 + (int)Math.Round(x * 542);
        private static int Top(double y) => 250 + (int)Math.Round((1 - y) * 296);
        internal Rect Add => new(Left(ButtonX) - 18, Top(ButtonY) - 18, 36, 37);
        internal int CenterX => Left(X);
        internal int CenterY => Top(Y);
    }

    // SpringPoem music layers 0x1f0018, 0x1f2160, 0x1f2ba0. Pink, blue, yellow within each score.
    private static readonly Note[][] Notes =
    [
        [
            new(.60,.84,.528,.88), new(.81,.44,.74,.48),
            new(.82,.84,.732,.84), new(.41,.53,.32,.53),
            new(.56,.18,.50,.28)
        ],
        [
            new(.81,.78,.74,.82), new(.21,.51,.14,.55), new(.53,.205,.46,.23),
            new(.49,.49,.407,.497), new(.88,.18,.803,.206),
            new(.37,.78,.31,.88), new(.72,.5,.66,.61)
        ],
        [
            new(.79,.82,.72,.86), new(.28,.51,.21,.55), new(.83,.49,.76,.53), new(.55,.205,.48,.23),
            new(.22,.86,.14,.88), new(.49,.49,.407,.497), new(.88,.18,.803,.206),
            new(.58,.82,.52,.93), new(.69,.5,.63,.61), new(.22,.18,.16,.28)
        ]
    ];
    private readonly Stopwatch lights = Stopwatch.StartNew();

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game)
    {
        void Center(string key, int x, int y)
        {
            var art = content.Picture(key);
            g.DrawImage(art, x - art.Width / 2, y - art.Height / 2);
        }

        void Button(Rect box, string key, string label, bool enabled)
        {
            if (content.Culture == ManorLanguage.Simplified || key == "ClaimDisabled")
                Center("SpringPoem" + key, box.X + box.Width / 2, box.Y + box.Height / 2);
            else hud.Button(g, box, label, enabled);
        }

        QuestBulletin.Shade(g);
        g.ColorizeImages = false;
        g.DrawImage(content.Picture("SpringPoemBoard"), 38, 51);
        g.DrawImage(content.Picture("SpringPoemRuleButton"), Rules.X, Rules.Y);
        Center("SpringPoemTitle" + Chapters[chapter], 379, 231);
        g.DrawImage(content.Picture("SpringPoemMusic" + Chapters[chapter]), 133, 250);
        var score = SpringPoem.Chapters[chapter];
        if (replay)
        {
            for (int i = 0; i < Notes[chapter].Length; ++i)
            {
                Note note = Notes[chapter][i];
                bool filled = game.SpringFilled(chapter, i);
                Center("SpringPoemNote" + score.ColorAt(i) + (filled ? "" : "Off"), note.CenterX, note.CenterY);
                if (!filled) g.DrawImage(content.Picture("SpringPoemAdd"), note.Add.X, note.Add.Y);
                else if ((lights.ElapsedMilliseconds / 120 + i * 3) % (Playing ? 6 : 15) < 2)
                    Center("SpringPoemGlint", note.CenterX - 11, note.CenterY - 11);
            }
            Rewards(g, hud, content, score, false);
        }
        else g.DrawImage(content.Picture("SpringPoemEnded"), 322, 329);
        if (replay && chapter < game.SpringStage) Button(Claim, "Claimed", "已领取", false);
        else Button(Claim, CanClaim(game) ? "Claim" : "ClaimDisabled", "领奖", CanClaim(game));
        Center(CanPlay(game) ? "SpringPoemPlay" : "SpringPoemPlayDisabled", Play.X + 49, Play.Y + 49);
        var left = content.Picture(chapter > 0 ? "SpringPoemArrow" : "SpringPoemArrowOff");
        g.DrawImageMirror(left, Previous, new(0, 0, left.Width, left.Height), true);
        g.DrawImage(content.Picture(chapter < Last(game) ? "SpringPoemArrow" : "SpringPoemArrowOff"), Next.X, Next.Y);
        QuestBulletin.Controls(g, content, false, false);
        if (rulesOpen)
        {
            QuestBulletin.Shade(g);
            g.DrawImage(content.Picture("SpringPoemRules"), 146, 115);
            if (replay)
            {
                Button(Divine, "Go", "现在就去", true);
                Button(exchange, "Go", "现在就去", true);
            }
            g.DrawImage(content.Picture("SpringPoemRuleClose"), CloseRules.X, CloseRules.Y);
        }
        else if (prize)
        {
            QuestBulletin.Shade(g);
            g.DrawImage(content.Picture("SpringPoemPrize"), 146, 115);
            if (content.Culture != ManorLanguage.Simplified)
                hud.Button(g, new(203, 167, 623, 75), "恭喜你完成乐章，请点击领取奖励！", true);
            Rewards(g, hud, content, score, true);
        }
        if (Prompt != null)
        {
            ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
            Prompt.Draw(g, hud, content);
        }
    }

    private static void Rewards(DrawingContext g, ManorHud hud, ManorContent content, SpringChapter score, bool prize)
    {
        content.Catalog.Icon(score.Item)?.Fit(g, content, prize ? new(264, 300, 132, 152) : new(116, 570, 97, 96));
        Bonus("QuestXp", prize ? 477 : 297);
        Bonus("HudGold", prize ? 604 : 429);

        void Bonus(string key, int x)
        {
            int y = prize ? 388 : 642;
            var art = content.Picture(key);
            g.DrawImage(art, x - art.Width / 2, y - art.Height / 2);
            string value = score.Bonus.ToString();
            hud.Text(g, value, x - hud.TextWidth(value, 22) / 2, y + 14, 22, ManorHud.Ink);
        }
    }
}
