using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Client.Animation;
using WindEngine;
using WindEngine.UI.Layout;

namespace MoleWorld.Client.Tasks;

internal sealed class TutorialGiftView
{
    internal static readonly Rect ConfirmBounds = new(459, 438, 122, 52);
    private static readonly Rect LabelBounds = new(377, 290, 270, 107);
    private const int FontSize = 18;
    private readonly ManorContent content;
    private readonly ASpriteSheet present;
    private readonly string message;

    internal TutorialGiftView(ManorContent content, string? itemName = null)
    {
        this.content = content;
        var data = content.Data("TutorialGiftSheetMotion");
        using var stream = new MemoryStream(data, writable: false);
        present = ASpriteSheet.Load(stream, content.Picture("TutorialGiftSheet"));
        using var doc = JsonDocument.Parse(data);
        var labels = doc.RootElement.GetProperty("messages");
        message = itemName == null ? labels.GetProperty("GIFT_MESSAGE_VIPGOLD").GetString()! :
            labels.GetProperty("GIFT_MESSAGE").GetString()!.Replace("%@", itemName.ToUpperInvariant());
    }

    internal void Draw(DrawingContext g, ManorHud hud, double elapsedSinceOpen)
    {
        g.PushState();
        ManorHud.ShadeViewport(g, new(0, 0, 0, 180));
        g.DrawImage(content.Picture("TravelMessage"), 309, 240);
        g.DrawImage(content.Picture("QuestConfirm"), ConfirmBounds.X, ConfirmBounds.Y);
        hud.Wrap(g, message, LabelBounds, FontSize, new Color(255, 255, 204), alignment: UiHorizontalAlignment.Center);
        // A separate, zero-sized CCSprite at the middle of the scene owns the looping gift.
        present.Draw(g, 0, elapsedSinceOpen, 512, 384);
        g.PopState();
    }
}
