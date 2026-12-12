using WindEngine.Graphics.Drawing;
using WindEngine;

namespace MoleWorld.Client.WashRoom;

public sealed partial class WashRoomGame
{
    private static readonly Rect GuideTab = new(839, 170, 93, 88);
    private static readonly Rect RecordTab = new(839, 260, 93, 88);
    private static readonly Rect StartSign = new(792, 574, 176, 108);
    internal bool ShowingRecords => screen == Screen.Records;

    internal void SelectGuideTab(bool recordsPage)
    {
        if (screen is Screen.Guide or Screen.Records)
            screen = recordsPage ? Screen.Records : Screen.Guide;
    }

    private void DrawGuide(DrawingContext g, ManorHud hud, ManorContent content, Rect view, Rect controlsViewport)
    {
        var ui = ArcadeUi ??= new(content);
        ui.DrawFrame(g, 1024, 768, 8, false, viewport: view, controlsViewport: controlsViewport);
        Sprite(g, "game_guide_back", 512, 384);
        if (!ShowingRecords)
            Sprite(g, "introductions", 512, 384);
        else
        {
            for (int i = 0; i < 3; i++)
            {
                float y = 384 + (i - 1) * 115.2f;
                string medal = $"medal_{i + 1}";
                Sprite(g, "columnBack", 512, y);
                Sprite(g, medal, 340, y - frames[medal].Height / 2f);
                Sprite(g, $"ranking_{i + 1}", 512 - 344 * .3f, y);
                string count = (i < records.Length ? records[i] : 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
                const int scoreFont = 32;
                hud.Text(g, count, 546 - hud.TextWidth(count, scoreFont) / 2,
                    (int)y - hud.LineHeight(scoreFont) / 2, scoreFont, Color.White);
            }
        }
        Sprite(g, "commander", 159, 607);
        ui.DrawSprite(g, 1024, 768, "menu_back", 880, 628, mirror: true);
        ui.DrawSprite(g, 1024, 768, "play", 902, 629);
        Sprite(g, "achieve_back", 885, 223);
        Sprite(g, "achieve_back", 885, 313);
        g.PushState();
        g.SetColorizeImages(true);
        g.SetColor(new Color(255, 255, 255, ShowingRecords ? 100 : 255));
        Sprite(g, "gamePlayIntroduction", 895, 213);
        g.SetColor(new Color(255, 255, 255, ShowingRecords ? 255 : 100));
        Sprite(g, "medal_1", 895, 303);
        g.PopState();
    }
}
