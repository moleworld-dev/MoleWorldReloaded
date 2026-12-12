using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Client.Residents;
using WindEngine;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;

namespace MoleWorld.Client;

internal sealed class ManorCameraResultView(Image photo)
{
    private enum Control { Back, WeChat, Sina, Follow }

    // share-iPad.plist defines the capture at (512, 402.5) in Cocos coordinates and scales it to 46%.
    private static readonly Rect Preview = new(276, 189, 471, 353);
    private static readonly Rect[] Controls =
    [
        new(884, 652, 132, 132),
        new(807, 429, 104, 78),
        new(807, 318, 104, 78),
        new(783, 204, 172, 129)
    ];

    private bool follow = true;
    private UiButtonNode[] buttons = [];
    private Control focusAfterNotice;
    private ResidentMessageBox? notice;

    internal void Draw(DrawingContext g, ManorHud hud, ManorContent content)
    {
        g.PushState();
        ManorHud.ShadeViewport(g, new(20, 20, 20, 200));
        g.SetColor(Color.White);
        g.FillRect(Preview.X - 3, Preview.Y - 3, Preview.Width + 6, Preview.Height + 6);
        g.DrawImage(photo, Preview.X, Preview.Y, Preview.Width, Preview.Height);
        DrawCentered("CameraResultShare1", 847, 184);
        DrawCentered("CameraBack", 950, 718);
        DrawCentered("CameraResultShare6", 520, 508);
        DrawCentered("CameraResultShare2", 869, 247);
        DrawCentered("CameraResultShare1", 180, 184, mirrored: true);
        if (follow) DrawCentered("CameraResultShare3", 815, 269);
        DrawCentered("CameraResultShare4", 880, 268);
        DrawCentered("CameraResultShare5", 859, 344);
        DrawCentered("CameraResultWeChat", 859, 455);
        int focused = Array.FindIndex(buttons, button => button.IsFocusVisible);
        if (focused >= 0 && notice == null)
        {
            var bounds = Controls[focused];
            g.SetColor(ManorHud.Cream);
            g.DrawRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }
        g.PopState();
        notice?.Draw(g, hud, content);

        void DrawCentered(string resource, int x, int y, bool mirrored = false)
        {
            var image = content.Picture(resource);
            var target = new Rect(x - image.Width / 2, y - image.Height / 2, image.Width, image.Height);
            g.DrawImageMirror(image, target, new(0, 0, image.Width, image.Height), mirrored);
        }
    }

    internal ResidentMessageBox? Prompt => notice;
    internal void DismissNotice() => notice = null;

    internal void AddControls(UiNode parent, Func<Rect, string, Action, UiButtonNode> add, Action close)
    {
        string[] labels = ["返回", "微信", "微博", "关注"];
        buttons = new UiButtonNode[Controls.Length];
        for (int index = Controls.Length - 1; index >= 0; index--)
        {
            var control = (Control)index;
            buttons[index] = add(Controls[index], labels[index], () =>
            {
                if (Activate(control)) close();
            });
            buttons[index].Navigation.TabIndex = Controls.Length - 1 - index;
        }
        parent.Navigation.DefaultFocus = buttons[(int)focusAfterNotice];
        for (int i = 0; i < buttons.Length; i++)
        {
            var navigation = buttons[i].Navigation;
            navigation.Up = navigation.Right = buttons[(i + 1) % buttons.Length];
            navigation.Down = navigation.Left = buttons[(i + buttons.Length - 1) % buttons.Length];
        }
    }

    private bool Activate(Control control)
    {
        if (control == Control.Back) return true;
        if (control == Control.Follow) follow = !follow;
        else
        {
            focusAfterNotice = control;
            notice = ResidentMessageBox.Notice("照片已保存在本地。可以在照片文件夹中查看和分享。");
        }
        return false;
    }
}
