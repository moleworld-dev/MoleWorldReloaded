using MoleWorld.Client;
using WindEngine.UI.Containers;
using WindEngine.UI.Core;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;

internal sealed partial class ManorVerification
{
    private void VerifyShelfPhysics()
    {
        var shelf = new StoreShelf(120);
        shelf.AddChild(new UiPanelNode { Layout = UiLayoutSpec.Absolute(0, 0, 300, 3300) });
        var root = new UiRoot(shelf) { AutoUpdateViewportFromScreen = false };
        root.UpdateViewport(300, 300);
        double clock = 1;
        void Drag(int from, int to, double duration = .05, double hold = 0)
        {
            void Pointer(UiPointerPhase phase, int y, int previous) =>
                root.InputRouter.HandlePointer(new(UiPointerKind.Touch, 17, new(120, y), new(120, previous),
                    UiPointerButton.Primary, phase, 0, true) { TimestampSeconds = clock });
            Pointer(UiPointerPhase.Down, from, from);
            clock += duration;
            Pointer(UiPointerPhase.Move, to, from);
            clock += hold;
            Pointer(UiPointerPhase.Up, to, to);
            clock += .5;
        }
        void Advance(int frames)
        {
            for (int i = 0; i < frames; ++i) shelf.Advance(root);
        }

        Drag(230, 130, hold: .2);
        Advance(15);
        Require(shelf.ScrollY == 100, "A stationary finger does not fling old movement on release.");
        Drag(230, 130, duration: .5);
        float slowRelease = shelf.ScrollY;
        Advance(1);
        float slow = shelf.ScrollY - slowRelease;
        Drag(230, 130);
        float quickRelease = shelf.ScrollY;
        Advance(1);
        float fast = shelf.ScrollY - quickRelease;
        Require(slow > 0 && fast > slow * 2, "Release speed changes momentum for the same drag distance.");
        Advance(220);
        float rested = shelf.ScrollY;
        Advance(30);
        Require(rested > quickRelease + fast && rested < 3000 && shelf.ScrollY == rested,
            "A fling decays to rest inside a long shelf.");
        Drag(250, 80);
        Advance(3);
        Drag(80, 250);
        float reverse = shelf.ScrollY;
        Advance(3);
        Require(shelf.ScrollY < reverse, "A reverse drag immediately takes ownership of a moving shelf.");

        shelf.SetScrollOffset(0, 2895);
        Drag(230, 130);
        Advance(12);
        Require(shelf.ScrollY == 3000, "The final card stops at the lower bound without bounce.");
        shelf.SetScrollOffset(0, 105);
        Drag(130, 230);
        Advance(12);
        Require(shelf.ScrollY == 0, "The first card stops at the upper bound without bounce.");
        Console.WriteLine($"Shelf inertia: slow {slow:F1}, fast {fast:F1} px per tick. Hold, reverse, natural stop and both limits passed.");
    }
}
