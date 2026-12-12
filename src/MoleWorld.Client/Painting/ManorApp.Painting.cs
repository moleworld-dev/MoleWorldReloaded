using WindEngine.Input;
using MoleWorld.Client.Painting;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const string PaintingKey = "manor/paintings.bin";
    private PaintingRoom? painting;
    private PaintingBook? paintingBook;
    private string? paintingError;

    private void OpenPainting()
    {
        if (painting == null)
        {
            paintingBook = new();
            if (Storage?.UserData.Read(PaintingKey) is {} bytes)
            {
                try { paintingBook = PaintingBook.Restore(bytes); }
                catch (Exception e) when (e is InvalidDataException or EndOfStreamException)
                {
                    Storage.UserData.Write("manor/paintings-unreadable.bin",bytes);
                    paintingError = "旧画册无法读取，已保留原文件";
                }
            }
            painting = new(Render.GraphicsDriver,paintingBook,content);
        }
        painting.Open(Game.Level);
        page = Page.Painting;
    }

    private void FinishPaintingInput()
    {
        SavePainting();
        if (painting!.Closed) page = Page.Manor;
    }

    private void SavePainting()
    {
        if (paintingBook?.Dirty != true || Storage == null) return;
        try
        {
            Storage.UserData.Write(PaintingKey,paintingBook.Serialize());
            paintingBook.Dirty = false;
            paintingError = null;
        }
        catch (IOException) { paintingError = "画册写入失败，稍后重试"; }
    }

    private void UpdatePainting(double seconds)
    {
        var pad = Input.Controller.ActiveGamepad;
        int dx = (!keys.IsKeyUp(KeyCode.Right) || pad.Buttons.HasFlag(InputGamePadButtons.DPadRight) ? 1 : 0)
            - (!keys.IsKeyUp(KeyCode.Left) || pad.Buttons.HasFlag(InputGamePadButtons.DPadLeft) ? 1 : 0);
        int dy = (!keys.IsKeyUp(KeyCode.Down) || pad.Buttons.HasFlag(InputGamePadButtons.DPadDown) ? 1 : 0)
            - (!keys.IsKeyUp(KeyCode.Up) || pad.Buttons.HasFlag(InputGamePadButtons.DPadUp) ? 1 : 0);
        var stick = pad.LeftStick;
        float speed = (float)Math.Min(seconds,.1) * 260;
        painting!.Aim((dx + (Math.Abs(stick.X) > .15f ? stick.X : 0)) * speed,
            (dy - (Math.Abs(stick.Y) > .15f ? stick.Y : 0)) * speed);
    }
}
