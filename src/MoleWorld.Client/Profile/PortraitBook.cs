using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Input;

namespace MoleWorld.Client.Profile;

internal sealed class PortraitBook(PlayerPortraits portraits, ManorContent content, Action beginNameEdit)
{
    private const int Columns = 14, Pitch = 60, IconSize = 47;
    private static readonly Color Background = new(239, 170, 66);
    private static readonly Rect Close = new(945, 10, 69, 69);
    private UiButtonNode[] choices = [];
    private string hint = "";
    private Rect editButton;
    internal Rect NameEditBounds { get; private set; }

    // AvatarLayer.test places the first icon at Cocos (120,508), regardless of account status.
    internal static Rect Slot(int id) => new(120 + id % Columns * Pitch - IconSize / 2,
        768 - 508 + id / Columns * Pitch - IconSize / 2, IconSize, IconSize);

    internal void Open()
    {
        hint = "";
    }

    internal void Draw(DrawingContext g, ManorHud hud, double time, long receivedLikes, bool editingName = false)
    {
        g.SetColorizeImages(false);
        g.SetColor(Background);
        g.FillRect(0, 0, 1024, 768);
        g.DrawImage(content.Picture("IpadStoreBack"), 0, 0);
        var strip = content.Picture("IpadStoreBottomStrip");
        // The retail layer explicitly scales this ten-pixel-wide strip to 1.2 × the viewport.
        int stripWidth = (int)Math.Round(1024 * 1.2);
        g.DrawImage(strip, 512 - stripWidth / 2, 768 - IpadUi.StoreItemsback.Y, stripWidth, strip.Height);
        g.DrawImage(content.Picture("IpadButtonClose"), Close.X, Close.Y);
        DrawAccount(g, hud, receivedLikes, editingName);
        foreach (var icon in portraits.Icons)
        {
            var slot = Slot(icon.Id);
            bool locked = !portraits.IsUnlocked(icon.Id);
            g.SetColorizeImages(locked);
            if (locked) g.SetColor(new Color(127, 127, 127));
            portraits.Draw(g, icon.Id, slot, time);
            g.SetColorizeImages(false);
            if (locked && icon.Rank > 0)
            {
                var badge = content.Picture("ProfileRank" + icon.Rank);
                g.DrawImage(badge, slot.X + IconSize - badge.Width, slot.Y);
            }
        }
        int focused = Array.FindIndex(choices, button => button.IsFocusVisible);
        var chosen = Slot(focused >= 0 ? focused : portraits.SelectedId);
        var ring = content.Picture("ProfileSelected");
        g.DrawImage(ring, chosen.X + (IconSize - ring.Width) / 2, chosen.Y + (IconSize - ring.Height) / 2);
        if (!string.IsNullOrEmpty(hint))
            hud.Text(g, hint, (1024 - hud.TextWidth(hint, IpadUi.UiFontSize)) / 2, 600, IpadUi.UiFontSize, ManorHud.Ink);
    }

    private void DrawAccount(DrawingContext g, ManorHud hud, long receivedLikes, bool editingName)
    {
        LayoutName(hud);
        int nameX = NameEditBounds.X, nameTop = NameEditBounds.Y, middle = nameTop + NameEditBounds.Height / 2;
        const int gap = 20, fontSize = 28;
        var label = content.Picture("ProfileNickname");
        g.DrawImage(label, nameX - gap - label.Width, middle - label.Height / 2);
        if (!editingName)
        {
            hud.LiteralText(g, portraits.DisplayNickname, nameX, nameTop, fontSize, new Color(99, 0, 1));
            g.DrawImage(content.Picture("ProfileEdit"), editButton.X, editButton.Y);
        }

        var like = content.Picture("ProfileLike");
        string likes = receivedLikes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        int likeX = 512 - (like.Width + gap + hud.TextWidth(likes, 36)) / 2;
        int likeMiddle = 768 - (IpadUi.StoreItemsback.Y - content.Picture("IpadStoreBottomStrip").Height) / 2;
        g.DrawImage(like, likeX, likeMiddle - like.Height / 2);
        hud.Text(g, likes, likeX + like.Width + gap, likeMiddle - hud.LineHeight(36) / 2, 36, new Color(255, 235, 66));
    }

    private void LayoutName(ManorHud hud)
    {
        // The hidden, unregistered ID (0) still contributes to the retail nickname's position.
        const int idSpriteWidth = 118, gap = 20, nameTop = 143, fontSize = 28;
        int nameX = 512 - (idSpriteWidth + gap + hud.TextWidth("0", 36)) / 2 + idSpriteWidth;
        NameEditBounds = new(nameX, nameTop, 300, hud.LineHeight(fontSize));
        var edit = content.Picture("ProfileEdit");
        editButton = new(nameX + hud.Font(fontSize).StringWidth(portraits.DisplayNickname) + gap,
            nameTop + NameEditBounds.Height / 2 - edit.Height / 2, edit.Width, edit.Height);
    }

    internal void AddControls(ManorHud hud, UiNode parent, Func<Rect, string, Func<bool>, bool, UiButtonNode> add)
    {
        LayoutName(hud);
        add(Close, "关闭个人资料", () => true, false);
        add(editButton, "编辑昵称", () => { beginNameEdit(); return false; }, false);
        choices = new UiButtonNode[portraits.Icons.Length];
        foreach (var icon in portraits.Icons)
        {
            int id = icon.Id;
            choices[id] = add(Slot(id), portraits.IsUnlocked(id) ? content.Format($"头像 {id + 1}") : content.Format($"未解锁头像 {id + 1}"), () =>
            {
                Choose(id);
                return false;
            }, true);
        }
        parent.Navigation.DefaultFocus = choices[portraits.SelectedId];
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            var button = choices[i];
            var navigation = button.Navigation;
            navigation.IsTabStop = false;
            navigation.Left = At(i - 1);
            navigation.Right = At(i + 1);
            navigation.Up = At(i - Columns);
            navigation.Down = At(i + Columns);
            button.FocusChanged += (_, focused) => { if (focused) hint = ""; };
            button.CommandRequested = (context, command) =>
            {
                if (command is not (UiCommand.PageUp or UiCommand.PageDown)) return false;
                context.InputRouter.SetFocus(At(index + (command == UiCommand.PageUp ? -2 : 2) * Columns));
                return true;
            };
        }

        UiButtonNode At(int index) => choices[Math.Clamp(index, 0, choices.Length - 1)];
    }

    private void Choose(int id)
    {
        var icon = portraits.Icons[id];
        hint = portraits.Wear(id) ? "" : icon.RequiredItem > 0 ?
            content.Format($"这个头像只有当你拥有了{ManorCatalog.Default.FindItem(icon.RequiredItem)?.Name}的时候才能解锁哦。") :
            content.Format($"庄园达到 {icon.Rank * 5} 级后可以使用这个头像。");
    }

}
