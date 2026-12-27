using WindEngine.Animation;
using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal static int ShutterAlpha(double elapsed)
    {
        float phase = (float)Math.Clamp(1 - Math.Abs(elapsed * 4 - 1), 0, 1);
        return (int)Math.Round(255d * Ease.InOutCubic(phase));
    }

    private void DrawStoreCamera(DrawingContext g)
    {
        if (cameraOrigin == Page.Island) island!.DrawCameraWorld(g, hud);
        else DrawScene(g);
        if (cameraResult == null && cameraFrame != NoCameraFrame) DrawCameraBorder(g);
        if (cameraShutterTime is double start)
        {
            double elapsed = animationTime - start;
            if (elapsed < .5)
            {
                ManorHud.ShadeViewport(g, new(255, 255, 255, ShutterAlpha(elapsed)));

                return;
            }
            CaptureCameraPhoto(g);
        }
        if (cameraResult != null) cameraResult.Draw(g, hud, content);
        else if (cameraFramesOpen) DrawCameraFrameList(g);
        else
        {
            Rect view = CameraControlsViewport, shutterBounds = CameraShutterButton;
            g.DrawImage(content.Picture("CameraMenuBack"), view.X + view.Width - 176, view.Y);
            var shutter = content.Picture("CameraShutter");
            g.DrawImageRotatedF(shutter, shutterBounds.X + shutterBounds.Width * .5f, shutterBounds.Y + shutterBounds.Height * .5f, -Math.PI / 18);
            Rect back = CameraBackButton, frames = CameraFramesButton;
            g.DrawImage(content.Picture("CameraBack"), back.X, back.Y);
            g.DrawImage(content.Picture("CameraFramesButton"), frames.X, frames.Y);
            var shine = content.Picture("CameraFrameShine");
            var transform = Transform2D.Identity;
            transform.Scale(.8f, .8f);
            transform.RotateDeg((float)((animationTime - cameraOpenedAt) * 24 % 360));
            g.DrawImageMatrix(shine, ref transform, new(0, 0, shine.Width, shine.Height), frames.X + 97.6f, frames.Y + 38.4f);
        }
        cameraNotice?.Draw(g, hud, content);
    }

    private void DrawCameraBorder(DrawingContext g)
    {
        g.PushState();
        g.ClipRect(DesignViewport);
        var side = content.Picture($"CameraFrame{cameraFrame}Left");
        var rim = content.Picture($"CameraFrame{cameraFrame}Top");
        // CameraLayer rotates both side strips clockwise. Opposite edges reuse the same pixels.
        Transform2D rotate = Transform2D.Identity;
        rotate.M00 = rotate.M11 = 0;
        rotate.M01 = -1;
        rotate.M10 = 1.05f;
        var source = new Rect(0, 0, side.Width, side.Height);
        g.DrawImageMatrix(side, ref rotate, source, side.Height * .5f, Height * .5f);
        g.DrawImageMatrix(side, ref rotate, source, Width - side.Height * .5f, Height * .5f);
        int w = (int)MathF.Round(rim.Width * 1.05f);
        g.DrawImage(rim, (Width - w) / 2, 0, w, rim.Height);
        g.DrawImage(rim, (Width - w) / 2, Height - rim.Height, w, rim.Height);
        g.PopState();
    }

    private void DrawCameraFrameList(DrawingContext g)
    {
        g.PushState();
        g.ClipRect(new Rect(0, FramePanelTop, Width, Height - FramePanelTop));
        g.Color = new Color(186, 96, 35);
        g.FillRect(0, FramePanelTop, Width, Height - FramePanelTop);
        cameraFrameList.Draw(g, DrawCameraFrameRows);
        var top = content.Picture("CameraFramePanelTop");
        var bottom = content.Picture("CameraFramePanelBottom");
        g.DrawImage(top, (Width - top.Width * 300) / 2, FramePanelTop, top.Width * 300, top.Height);
        g.DrawImage(bottom, (Width - bottom.Width * 300) / 2, Height - bottom.Height, bottom.Width * 300, bottom.Height);
        g.DrawImage(content.Picture("CameraFramePanelLeft"), 0, FramePanelTop);
        g.DrawImage(content.Picture("CameraFramePanelRight"), 954, FramePanelTop);
        g.PopState();
    }

    private void DrawCameraFrameRows(DrawingContext g)
    {
        float offset = cameraFrameList.Offset;
        for (int i = 0; i < CameraFrames.Length; i++)
        {
            int cx = (int)MathF.Round(FrameListLeft + (i + .5f) * FrameCellWidth);
            if (cx + FrameCellWidth / 2 < offset || cx - FrameCellWidth / 2 >= Width + offset) continue;
            const int cy = 657;
            int id = CameraFrames[i];
            if (id == NoCameraFrame)
            {
                var empty = content.Picture("CameraFrame91000Preview");
                g.DrawImage(empty, cx - empty.Width / 2, cy - empty.Height / 2);
            }
            else if (content.Catalog.Icon(id) is {} icon)
            {
                var dest = new Rect(cx - icon.Source.Width / 2, cy - icon.Source.Height / 2, icon.Source.Width, icon.Source.Height);
                icon.Draw(g, content, dest);
                int level = ManorCatalog.Default.FindItem(id)!.OfflineLevel;
                if (Game.Level >= level) continue;
                g.DrawImage(content.Retail.Get("StoreLockMask"), dest.X, dest.Y, dest.Width, dest.Height);
                string label = content.Format($"需要庄园 {level} 级");
                int font = IpadUi.UiFontSize;
                hud.Text(g, label, cx - hud.TextWidth(label, font) * .5f, cy, font, new Color(153, 51, 0));
            }
        }
    }
}
