using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

internal sealed partial class ManorStore
{
    private enum GuideKind { Category, Buy, Cell, ScrollUp, ScrollDown, Return, Edit }
    private readonly record struct StoreGuide(GuideKind Kind, Vector2 Center, TutorialDirection Direction);
    private (int? ObjectId, GuideKind? Kind) previousGuide;
    private double guideStarted;

    private StoreGuide? ResolveGuide(int? objectId)
    {
        StoreGuide? next = objectId.HasValue && purchaseDialog == null ? LocateGuide(objectId.Value) : null;
        var key = (objectId, next?.Kind);
        if (previousGuide != key)
        {
            previousGuide = key;
            guideStarted = animationTime;
        }
        return next;
    }

    private StoreGuide? LocateGuide(int objectId)
    {
        if (objectId == 0)
            return ButtonGuide(GuideKind.Edit, new(1024 * .685f + ToolbarRight, 768 * .17f + ToolbarTop), "storeButtonBack");
        var target = ManorCatalog.Default.FindItem(objectId);
        if (target is not { ShopType: 1 or 2, ShopSubType: >= 1 and <= 6 }) return null;

        if (group == 0 || group == target.ShopType)
        {
            int index = (group == 0 ? target.ShopType : target.ShopSubType) - 1;
            var center = Center(index, group == 0);
            // setMenuItemsPosition: uses the original half-pixel center of the 235-pixel board.
            return new(GuideKind.Category, new(center.X, center.Y - .5f - BoardSize * .5f), TutorialDirection.Down);
        }
        if (group != target.ShopSubType + 6 * target.ShopType - 2)
            return ButtonGuide(GuideKind.Return, new(1024 * .94f + ToolbarRight, 768 * .14f + ToolbarTop), "buttonStoreReturn");

        int indexInShelf = Array.FindIndex(items, item => item.Id == objectId);
        if (indexInShelf < 0) return null;
        if (indexInShelf == focused)
        {
            // setArrowPosition reads the buy button's position local to its left info board.
            float x = art!.Width("storeObjectInfoBoard") * .5f + art.Width("buttonStoreBuyNow") * .1f;
            float y = 768 - art.Height("storeObjectInfoBoard") * .11f - art.Height("buttonStoreBuyNow") * 1.5f;
            return new(GuideKind.Buy, new(x + DetailsX, y), TutorialDirection.Down);
        }

        var centerAtEdge = TutorialArrow.CellCenter(Card(indexInShelf), TutorialDirection.Right);
        float boardCenterY = 768 * .64f, halfVisibleHeight = art!.Height("storeObjectInfoBoard") * .4f;
        // The native table is 799 logical pixels wide. Its mask exposes only the right-hand shop board.
        float scrollArrowX = 550 + 799 * .25f + ShelfX + ShelfGrowth / 2;
        if (centerAtEdge.Y < boardCenterY - halfVisibleHeight)
            return new(GuideKind.ScrollUp, new(scrollArrowX, 768 - 480), TutorialDirection.Up);
        if (centerAtEdge.Y > boardCenterY + halfVisibleHeight)
            return new(GuideKind.ScrollDown, new(scrollArrowX, 768 - 30), TutorialDirection.Down);
        return new(GuideKind.Cell, centerAtEdge, TutorialDirection.Right);
    }

    private StoreGuide ButtonGuide(GuideKind kind, Vector2 center, string frame)
    {
        float width = art!.Width(frame);
        return new(kind, new(center.X - width * .5f, center.Y + width * .2f), TutorialDirection.Right);
    }

    private void DrawGuide(DrawingContext g, ManorContent content, StoreGuide guide) =>
        TutorialArrow.Draw(g, content, guide.Center, guide.Direction, animationTime - guideStarted);
}
