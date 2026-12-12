using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine;

namespace MoleWorld.Client.Tasks;

internal sealed class SpringPoemArchiveView
{
    private static readonly Rect Rules = new(56, 134, 96, 127);
    private static readonly Rect CloseRules = new(803, 74, 77, 102);
    private static readonly Rect Previous = new(365, 536, 37, 42), Next = new(431, 536, 37, 42);
    private static readonly string[] Chapters = ["Alice", "Sky", "Spring"];
    private int chapter;
    private bool rulesOpen;
    internal (int Chapter, bool RulesOpen) State => (chapter, rulesOpen);

    internal void Draw(DrawingContext g, ManorContent content)
    {
        QuestBulletin.Shade(g);
        g.DrawImage(content.Picture("SpringPoemBoard"), 38, 51);
        g.DrawImage(content.Picture("SpringPoemRuleButton"), Rules.X, Rules.Y);
        string suffix = Chapters[chapter];
        var title = content.Picture("SpringPoemTitle" + suffix);
        g.DrawImage(title, 379 - title.Width / 2, 231 - title.Height / 2);
        g.DrawImage(content.Picture("SpringPoemMusic" + suffix), 133, 250);
        g.DrawImage(content.Picture("SpringPoemEnded"), 322, 329);
        g.DrawImage(content.Picture("SpringPoemClaimDisabled"), 492, 638);
        g.DrawImage(content.Picture("SpringPoemPlayDisabled"), 737, 627);
        var arrow = content.Picture("SpringPoemArrow");
        if (chapter > 0) g.DrawImageMirror(arrow, Previous, new(0, 0, arrow.Width, arrow.Height), true);
        if (chapter < Chapters.Length - 1) g.DrawImage(arrow, Next.X, Next.Y);
        QuestBulletin.Controls(g, content, false, false);
        if (!rulesOpen) return;
        QuestBulletin.Shade(g);
        g.DrawImage(content.Picture("SpringPoemRules"), 146, 115);
        g.DrawImage(content.Picture("SpringPoemRuleClose"), CloseRules.X, CloseRules.Y);
    }

    private bool Back()
    {
        if (!rulesOpen) return true;
        rulesOpen = false;
        return false;
    }

    internal IEnumerable<QuestControl> Controls(Action close)
    {
        if (rulesOpen)
        {
            yield return QuestControl.Command(CloseRules, "关闭规则", () => rulesOpen = false);
            yield break;
        }
        yield return QuestControl.Command(QuestBulletin.Back, "返回活动日历", close);
        yield return QuestControl.Command(Rules, "活动规则", () => rulesOpen = true);
        if (chapter > 0) yield return QuestControl.Command(Previous, "上一章", () => Turn(-1));
        if (chapter < Chapters.Length - 1) yield return QuestControl.Command(Next, "下一章", () => Turn(1));
    }

    internal bool Key(KeyCode key)
    {
        if (key is KeyCode.Escape or KeyCode.Back) return Back();
        if (rulesOpen) return false;
        if (key == KeyCode.Left) Turn(-1);
        if (key == KeyCode.Right) Turn(1);
        if (key is KeyCode.Space or KeyCode.Return) rulesOpen = true;
        return false;
    }

    private void Turn(int delta) => chapter = Math.Clamp(chapter + delta, 0, Chapters.Length - 1);
}
