using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;
using WindEngine.UI.Overlays;

namespace MoleWorld.Client;

internal sealed partial class ManorStore
{
    // Artwork comes from the retail atlases. The input router owns button capture and activation.
    private sealed class StoreButton : UiButtonNode
    {
        internal Action<DrawingContext, Rect>? Paint;
        protected override void DrawSelf(DrawingContext g) => Paint?.Invoke(g, GetAbsoluteBounds().ToRect());
        internal ManorStore? CardOwner;
        private bool stopTap;

        protected override bool OnPointerEvent(UiInputRouter router, UiPointerEvent e)
        {
            if (e.Button == UiPointerButton.Secondary) return false;
            if (e.Phase == UiPointerPhase.Down) stopTap = CardOwner?.shelf.StopMotion() == true;
            if (stopTap && e.Phase == UiPointerPhase.Up) e = e with { Phase = UiPointerPhase.Cancel };
            // Pointer down focuses the card under the finger before we know it's a drag.
            // Restore the displayed product on cancellation, without scrolling it into view.
            if (e.Phase == UiPointerPhase.Cancel && CardOwner is { } shop && router.FocusedNode == this &&
                (uint)shop.focused < (uint)shop.choices.Count && router.CanFocus(shop.choices[shop.focused]))
                router.SetFocus(shop.choices[shop.focused], false);
            return base.OnPointerEvent(router, e);
        }
    }

    private readonly UiPanelNode controls = new() { Layout = UiLayoutSpec.Fill() };
    private readonly StoreShelf shelf = new(120)
    {
        Layout = UiLayoutSpec.Absolute(Table.X, Table.Y, Table.Width, Table.Height)
    };

    private readonly UiModalLayerNode modal = new() { DrawScrim = false, DismissOnBack = false, DismissOnCancel = false };
    private UiRootHandle storeRoot = null!;
    private ManorHud storeHud = null!;
    private DateTimeOffset frameTime;
    private Rect viewport = new(0, 0, ManorApp.Width, ManorApp.Height);
    private Rect safeViewport;
    private Func<Rect, Rect> constrainViewport = null!;
    private StoreLayout Layout => new(viewport, safeViewport);
    private int ToolbarRight => Layout.ToolbarRight;
    private int ToolbarTop => Layout.ToolbarTop;
    private Func<Rect> currentViewport = null!;
    private int Columns => Layout.Columns;
    private int DetailsX => Layout.DetailsX;
    private Rect ShelfArea => Layout.ShelfArea;
    private ResidentMessageBox? activePrompt;
    private StoreButton? buyButton;
    private Func<bool>? pendingActivation;
    private int? activeTouch;
    private (int Index, long Time)? lastCardTap;
    private readonly List<StoreButton> choices = [];
    internal bool HasActivation => pendingActivation != null;

    internal void AttachControls(UiManager ui, ManorHud hud, Func<bool> visible, Func<Rect> getViewport, Func<Rect, Rect> constrainViewport)
    {
        storeHud = hud;
        shelf.AccessibleName = assets.Text("商品货架");
        shelf.ScrollChanged += _ => lastCardTap = null;
        currentViewport = getViewport;
        this.constrainViewport = constrainViewport;
        var panel = new UiPanelNode();
        panel.AddChild(controls);
        panel.AddChild(modal);
        var root = new UiRoot(panel) { AutoUpdateViewportFromScreen = false, BlocksPointerInput = true };
        // WindEngine continues routing a captured touch even when the root stops accepting new pointers.
        root.BindHost(null, visible, null, () => activeTouch == null);
        storeRoot = ui.AddRoot(root);
        root.UpdateViewport(ManorApp.Width, ManorApp.Height);
    }

    internal void DisposeControls() => storeRoot?.Dispose();
    internal void ResetPointer()
    {
        activeTouch = null;
        pendingActivation = null;
        lastCardTap = null;
        shelf.StopMotion();
    }

    internal void AdvanceShelf()
    {
        if (!Menu && !modal.HasModal) shelf.Advance(storeRoot.Root);
    }

    internal void LayoutStore(FarmGame game)
    {
        var next = currentViewport();
        if (next == viewport && constrainViewport(next) == safeViewport) return;
        int firstIndex = Scroll / RowHeight * Columns;
        int rowOffset = Scroll % RowHeight;
        BuildControls(game);
        shelf.SetScrollOffset(0, firstIndex / Columns * RowHeight + rowOffset);
    }

    private StoreButton AddButton(UiNode parent, string name, Rect area, Func<bool>? action = null)
    {
        // The original grid uses directional keys to select and Enter to buy.
        if (parent == controls)
            area = area with { X = area.X - viewport.X, Y = area.Y - viewport.Y };
        var button = new StoreButton
        {
            Layout = UiLayoutSpec.Absolute(area.X, area.Y, area.Width, area.Height),
            AccessibleName = assets.Text(name), Focusable = false, Activated = _ => pendingActivation = action
        };
        parent.AddChild(button);
        return button;
    }

    private void BuildControls(FarmGame game)
    {
        lastCardTap = null;
        viewport = currentViewport();
        safeViewport = constrainViewport(viewport);
        controls.ClearChildren();
        shelf.ClearChildren();
        choices.Clear();
        buyButton = null;
        pendingActivation = null;
        int right = ToolbarRight;
        int top = ToolbarTop;
        var back = AddButton(controls, "返回", new(913 + right, 25 + top, 111, 166), () => Back(game));
        var root = storeRoot.Root.RootNode;
        root.GamepadScrollTarget = Menu ? null : shelf;
        root.GamepadCommandRequested = (router, command) => command switch
        {
            GamepadCommand.Back or GamepadCommand.Pause => router.PressAndActivate(back),
            GamepadCommand.MovePrevious when !Menu => router.HandleCommand(UiCommand.PageUp),
            GamepadCommand.MoveNext when !Menu => router.HandleCommand(UiCommand.PageDown),
            _ => false
        };
        AddButton(controls, "主菜单", new(234 + safeViewport.X, top, 116, 90), () => { playSound(37); Destination = Exit.Menu; return true; });
        AddButton(controls, "布置", new(665 + right, 80 + top, 72, 110), () => { playSound(37); Destination = Exit.Edit; return true; });
        AddButton(controls, "会员详情", new(747 + right, 80 + top, 73, 110), () => { Destination = Exit.Vip; return true; });
        AddButton(controls, "拍照", new(828 + right, 80 + top, 75, 110), () => { PhotoRequested = true; return false; });
        if (Menu)
        {
            for (int i = 0; i < Groups.Length; i++)
            {
                int category = Groups[i];
                var center = Center(i, group == 0);
                int half = group == 0 ? 94 : BoardSize / 2;
                var button = AddButton(controls, Art.Names[category], new((int)center.X - half, (int)center.Y - 117, half * 2, 266),
                    () => OpenCategory(game, category));
                choices.Add(button);
            }
            if (group == 0 && recommendations.Length > 0)
                AddButton(controls, "购买推荐商品", new(425, 672, 175, 63), () =>
                {
                    // onBuyRecommendedObjectMenuSelected: only opens the shelf and highlights the item.
                    playSound(37);
                    SetGroup(game, 3);
                    RevealProduct(recommendations[featured].Id);
                    return false;
                });
        }
        else
        {
            if (group is 6 or Seeds)
                AddButton(controls, "农场园艺", new(465 + DetailsX, 122, 140, 51), () => { SetGroup(game, group == Seeds ? 6 : Seeds); return false; });
            if (group != Inventory)
                AddButton(controls, "查看仓库", new(338 + DetailsX, 122, 120, 51), () => { SetGroup(game, Inventory); return false; });
            buyButton = AddButton(controls, group switch { Inventory => "取出并摆放", Seeds => "选择品种", _ => SelectedShell?.ActionLabel ?? "购买" },
                Layout.Buy, () => Choose(game, now()));
            controls.AddChild(shelf);
            var areaOnScreen = ShelfArea;
            shelf.Layout = UiLayoutSpec.Absolute(areaOnScreen.X - viewport.X, areaOnScreen.Y - viewport.Y, areaOnScreen.Width, areaOnScreen.Height);
            int rows = (ProductCount + Columns - 1) / Columns;
            var grid = shelf.Add(new UiPanelNode { Layout = UiLayoutSpec.Absolute(0, 0, areaOnScreen.Width, rows * RowHeight) });
            for (int i = 0; i < ProductCount; i++)
            {
                int index = i;
                var area = new Rect(8 + index % Columns * StoreLayout.ColumnWidth, 8 + index / Columns * RowHeight, 207, 207);
                string name = index < items.Length ? items[index].Name : Art.Shells[index - items.Length].Name;
                var button = AddButton(grid, name, area);
                button.CardOwner = this;
                button.Activated = context =>
                {
                    bool keyboard = context.InputRouter.FocusVisible;
                    pendingActivation = () => ActivateCard(game, index, keyboard);
                };
                button.Paint = (g, bounds) => DrawCard(g, storeHud, game, frameTime, index, bounds);
                choices.Add(button);
            }
        }
        BindChoices();
        SyncPrompt(game);
        storeRoot.Root.UpdateViewport(viewport.X, viewport.Y, viewport.Width, viewport.Height);
        shelf.StopMotion();
        shelf.SetScrollOffset(0, 0);
        storeRoot.SetFocused();
        if (!modal.HasModal && choices.Count > 0) storeRoot.InputRouter.SetFocus(choices[Menu ? menuFocus : focused], false);
    }

    private bool ActivateCard(FarmGame game, int index, bool keyboard)
    {
        var time = now();
        long ms = time.ToUnixTimeMilliseconds();
        // NewStyleStoreItemsView.table:cellTouched: (0x3be540) accepts a second tap within 300 ms.
        bool doubleTap = group is >= 3 and <= 16 && index == focused && lastCardTap is { } last &&
            last.Index == index && ms - last.Time is >= 0 and < 300;
        storeRoot.InputRouter.SetFocus(choices[index], false);
        if (!keyboard && focused != index) playSound(37);
        SelectProduct(index);
        if (keyboard || doubleTap) return Choose(game, time);
        lastCardTap = (index, ms);
        return false;
    }

    private void BindChoices()
    {
        var group = new UiNavigationGroup();
        int stride = Menu ? 3 : Columns;
        StoreButton At(int i) => choices[Math.Clamp(i, 0, choices.Count - 1)];
        for (int i = 0; i < choices.Count; i++)
        {
            int index = i;
            var button = choices[i];
            button.Focusable = true;
            button.Navigation.Group = group;
            button.Navigation.TabIndex = i;
            button.Navigation.Up = At(i - stride);
            button.Navigation.Down = At(i + stride);
            button.Navigation.Left = At(i - 1);
            button.Navigation.Right = At(i + 1);
            button.FocusChanged += (_, selected) =>
            {
                if (!selected || !storeRoot.InputRouter.FocusVisible) return;
                if (Menu) { menuFocus = index; keyboardMenu = storeRoot.InputRouter.FocusVisible; }
                else { SelectProduct(index); }
            };
            if (!Menu)
                button.CommandRequested = (_, command) =>
                {
                    if (command is not (UiCommand.PageUp or UiCommand.PageDown)) return false;
                    Focus(Math.Clamp(index + (command == UiCommand.PageUp ? -2 : 2) * Columns, 0, choices.Count - 1));
                    return true;
                };
        }
    }

    internal void SyncPrompt(FarmGame game)
    {
        if (activePrompt == purchaseDialog) return;
        if (modal.HasModal)
        {
            // Preserve the current selection even when a resize rebuilt the whole shelf behind the dialog.
            int index = Menu ? menuFocus : focused;
            modal.PopTopModal(storeRoot.InputRouter);
            if (index >= 0 && index < choices.Count) storeRoot.InputRouter.SetFocus(choices[index], false);
        }
        activePrompt = purchaseDialog;
        if (activePrompt != null)
        {
            shelf.StopMotion();
            var dialog = new UiDialogNode { Layout = UiLayoutSpec.Center(ManorApp.Width, ManorApp.Height), DragEnabled = false };
            var yes = AddButton(dialog, "确定", activePrompt.ConfirmBounds, () => ResolvePurchase(!activePrompt!.IsNotice, game, now()));
            yes.Focusable = true;
            dialog.DefaultFocus = yes;
            if (!activePrompt.IsNotice)
            {
                var no = AddButton(dialog, "取消", activePrompt.CancelBounds, () => ResolvePurchase(false, game, now()));
                no.Focusable = true;
                yes.Navigation.Right = no;
                no.Navigation.Left = yes;
            }
            dialog.CancelRequested = dialog.BackRequested = _ => pendingActivation = () => ResolvePurchase(false, game, now());
            modal.PushModal(storeRoot.InputRouter, dialog);
        }
        storeRoot.Root.UpdateViewport(viewport.X, viewport.Y, viewport.Width, viewport.Height);
    }

    internal void CancelTouch(InputTouch touch)
    {
        if (touch.State == InputTouchState.CanceledAll || activeTouch == touch.Id) activeTouch = null;
    }

    internal void ObservePointer(InputEvent input)
    {
        if (input.Kind == InputEventKind.Touch)
        {
            var touch = input.TouchState;
            if (touch.State == InputTouchState.Pressed) activeTouch ??= touch.Id;
            if (touch.Id == activeTouch && touch.State == InputTouchState.Released)
                activeTouch = null;
        }
    }

    internal bool RunActivation(FarmGame game)
    {
        var action = pendingActivation;
        pendingActivation = null;
        if (action == null) return false;
        shelf.StopMotion();
        bool close = action();
        SyncPrompt(game);
        return close;
    }
}
