using WindEngine.Graphics.Drawing;
using System.Globalization;
using System.Text.Json;
using WindEngine;

namespace MoleWorld.Client;

internal sealed class CandyKitchenArt
{
    private readonly record struct Node(float X, float Y, float AnchorX, float AnchorY);
    private readonly Dictionary<string, Node> nodes = [];
    private readonly Dictionary<string, string> strings = [];

    internal CandyKitchenArt(ManorContent content)
    {
        using var data = JsonDocument.Parse(content.Data("CandyLayout"));
        foreach (var n in data.RootElement.GetProperty("nodes").EnumerateArray())
            if (n.GetProperty("id").GetString() is string id)
                nodes.Add(id, new(n.GetProperty("x").GetSingle(), n.GetProperty("y").GetSingle(),
                    n.GetProperty("anchorX").GetSingle(), n.GetProperty("anchorY").GetSingle()));
        foreach (var field in data.RootElement.GetProperty("strings").EnumerateObject())
            strings.Add(field.Name, field.Value.GetString()!);
    }

    internal string Text(string key) => strings[key];

    internal Rect Bounds(string node, ManorContent content, string? frame = null)
    {
        Node n = nodes[node];
        var image = content.Picture(frame ?? node);
        return new((int)MathF.Round(n.X - image.Width * n.AnchorX), (int)MathF.Round(n.Y - image.Height * n.AnchorY),
            image.Width, image.Height);
    }
}

public partial class ManorApp
{
    private void DrawCandyKitchen(DrawingContext g)
    {
        g.SetColorizeImages(false);
        g.SetColor(new(250, 226, 175));
        g.FillRect(0, 0, Width, Height);
        KitchenPicture(g, "CandyInfoBoard", 512, 203);
        hud.Wrap(g, kitchenArt!.Text(kitchenText), new(337, 203, 360, 160), 20, new(102, 0, 0), 24);
        var back = content.Picture("CandyChestBack");
        var front = content.Picture("CandyChest");
        g.DrawImage(back, 0, 20);
        g.DrawImageMirror(back, Width - back.Width, 23);
        DrawCandyShelf(g, true);
        DrawCandyShelf(g, false);
        g.DrawImage(front, 0, 30);
        g.DrawImageMirror(front, Width - front.Width, 30);
        g.DrawImage(content.Picture("CandyStoreBack"), 0, 0);
        g.DrawImage(content.Picture("CandyKitchen"), 0, 0);
        var title = content.Picture("CandyTitle");
        KitchenPicture(g, "CandyTitle", Width * .5f, title.Height * .8f);

        double age = pendingSweet == 0 ? -1 : animationTime - composeStarted;
        bool productOut = age >= 3;
        int fill = Math.Min(ingredients.Count, 3);
        if (!productOut && fill > 0)
            KitchenNode(g, "CandyMachineFruit1", "CandyMachineFruit" + fill);
        KitchenNode(g, "CandyMachinePart2");
        KitchenNode(g, "CandyMachineBar1", "CandyMachineBar" + (fill + 1));
        KitchenNode(g, "CandyBasketFront");
        if (!productOut && (fill == 0 || pendingSweet != 0)) KitchenNode(g, "CandyMachineCover");
        bool mixing = pendingSweet != 0 && !productOut;
        string lever = fill >= 2 && !productOut ? "CandyHandleStart" : "CandyHandleStop";
        var handle = kitchenArt.Bounds("CandyHandleStop", content, lever);
        var handleImage = content.Picture(lever);
        if (mixing) g.DrawImageRotatedF(handleImage, handle.X, handle.Y, -Math.PI / 3, 0, handle.Height);
        else g.DrawImage(handleImage, handle.X, handle.Y);
        KitchenNode(g, "CandyMachinePart1");
        KitchenNode(g, "CandyCancel1", (mouseDown || finger != null) && !drag &&
            ManorHud.Inside(KitchenControlBounds(CancelCandy), pressPoint) ? "CandyCancel2" : "CandyCancel1");
        var close = KitchenControlBounds(CloseCandy);
        g.DrawImage(content.Picture("QuestClose"), close.X, close.Y);

        foreach (var fruit in fallingFruit)
        {
            float t = Math.Clamp((float)((animationTime - fruit.Born) / .7), 0, 1);
            DrawKitchenFade(g, "CandyFruit" + fruit.Id, 512, 344 + 30 * t, .5f, 1 - t);
        }
        if (productOut)
        {
            float t = (float)(age - 3);
            float flight = Math.Clamp((t - .7f) / 1.5f, 0, 1);
            DrawKitchenFade(g, "CandySweet" + pendingSweet, 512 + flight * 260,
                374 - 40 * Math.Min(t * 2, 1) - 100 * flight, .6f, 1 - flight);
        }
        if (candyLesson != CandyLesson.None) DrawCandyLessonArrow(g);
        if (candyKeyboard && !candyGiftNotice && pendingSweet == 0)
        {
            var rect = KitchenControlBounds(candyFocus);
            g.SetColor(ManorHud.Cream);
            g.DrawRect(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4);
        }
        if (!candyGiftNotice) return;
        g.DrawImage(content.Picture("TravelMessage"), 309, 240);
        hud.Wrap(g, kitchenArt.Text("CANDY_SEND_FRUITS"), new(379, 285, 286, 110), 20, new(255, 255, 204), 24);
        g.DrawImage(content.Picture("TravelConfirm"), CandyGiftOk.X, CandyGiftOk.Y);
    }

    private void KitchenNode(DrawingContext g, string node, string? frame = null)
    {
        var box = kitchenArt!.Bounds(node, content, frame);
        g.DrawImage(content.Picture(frame ?? node), box.X, box.Y);
    }

    private void KitchenPicture(DrawingContext g, string id, float x, float y, float scale = 1)
    {
        var image = content.Picture(id);
        int w = (int)MathF.Round(image.Width * scale), h = (int)MathF.Round(image.Height * scale);
        g.DrawImage(image, (int)MathF.Round(x - w * .5f), (int)MathF.Round(y - h * .5f), w, h);
    }

    private void DrawKitchenFade(DrawingContext g, string id, float x, float y, float scale, float opacity)
    {
        g.PushState();
        g.SetColorizeImages(true);
        g.SetColor(new Color(255, 255, 255, (int)(255 * opacity)));
        KitchenPicture(g, id, x, y, scale);
        g.PopState();
    }

    private void DrawCandyLessonArrow(DrawingContext g)
    {
        float offset = 20 * (1 - Math.Abs((float)(animationTime % 1) * 2 - 1));
        var arrow = content.Picture("CandyGuideArrow");
        if (candyLesson is CandyLesson.BananaPear or CandyLesson.BananaPineapple)
        {
            g.DrawImageRotatedF(arrow, 255 - offset, 384 - arrow.Height * .5f, -Math.PI / 2, 0, arrow.Height * .5f);
            return;
        }
        bool cancel = candyLesson == CandyLesson.Cancel;
        KitchenPicture(g, "CandyGuideArrow", cancel ? 516 : 615, (cancel ? 663 : 561) - 40 + offset - arrow.Height * .5f);
    }

    private void DrawCandyShelf(DrawingContext g, bool fruit)
    {
        var list = fruit ? fruitList : sweetList;
        list.Draw(g, graphics => DrawCandyShelfRows(graphics, fruit, list.Offset));
    }

    private void DrawCandyShelfRows(DrawingContext g, bool fruit, float offset)
    {
        var items = fruit ? fruitShelf : sweetShelf;
        var sign = content.Picture("CandyNameBack");
        var plank = content.Picture("CandyClapboard");
        var digits = content.Picture("CandyShelfDigits");
        var bounds = CandyShelfBounds(fruit);
        int x = bounds.X;
        for (int i = 0; i < items.Count; i++)
        {
            int id = items[i], bottom = ShelfTop + (i + 1) * CandyRowHeight;
            if (bottom - offset <= ShelfTop || bottom - offset - CandyRowHeight >= ShelfTop + ShelfHeight) continue;
            int signX = x + (fruit ? 80 : 120);
            g.DrawImage(sign, signX - 44, bottom - 153 - sign.Height / 2, 88, sign.Height);
            int plankX = x + 92 - plank.Width / 2, plankY = bottom - 28 - plank.Height / 2;
            g.DrawImageMirror(plank, plankX, plankY, !fruit);
            g.PushState();
            if (fruit && pendingSweet == 0 && ingredients.Contains(id))
            {
                g.SetColorizeImages(true);
                g.SetColor(new(189, 189, 189));
            }
            KitchenPicture(g, (fruit ? "CandyFruit" : "CandySweet") + id, x + 97, bottom - 75.5f, fruit ? .8f : 1f);
            g.PopState();
            string name = MoleWorld.Simulation.ManorCatalog.Default.FindItem(id)!.Name;
            hud.Text(g, name, x + (fruit ? 80 : 118) - hud.TextWidth(name, 20) * .5f,
                bottom - 140 - 25, 20, new(102, 0, 0));
            int count = KitchenCount(id);
            g.PushState();
            if (fruit && count < 5) { g.SetColorizeImages(true); g.SetColor(new(255, 0, 0)); }
            KitchenPicture(g, "CandyShelfMultiply", x + 50, bottom - 15);
            float pen = x + 80;
            foreach (char c in count.ToString(CultureInfo.InvariantCulture))
            {
                int left = (int)MathF.Round(pen);
                pen += 21.6f;
                g.DrawImage(digits, new Rect(left, bottom - 26, (int)MathF.Round(pen) - left, 22), new Rect((c - '0') * 24, 0, 24, 24));
            }
            g.PopState();
        }
    }
}
