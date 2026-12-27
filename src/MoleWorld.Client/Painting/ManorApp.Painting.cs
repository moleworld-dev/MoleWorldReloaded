using WindEngine.Input;
using WindEngine.App.Storage;
using MoleWorld.Client.Painting;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const string PaintingKey = "manor/paintings.bin";
    private PaintingRoom? painting;
    private PaintingBook? paintingBook;
    private string? paintingError;
    private GameSave<PaintingBook>? paintingSave;

    internal static PaintingBook? DecodePaintingBook(ReadOnlyMemory<byte> data)
    {
        try { return PaintingBook.Restore(data.ToArray()); }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return null; }
    }

    private void OpenPainting()
    {
        if (painting == null)
        {
            paintingSave = Storage?.UserData.OpenSave<PaintingBook>(PaintingKey, DecodePaintingBook);
            var source = SaveSource.Missing;
            paintingBook = paintingSave?.Read(out source) ?? new();
            if (source == SaveSource.Backup)
            {
                paintingBook.Dirty = true;
                storageMessage = "已从备份恢复画册";
                SavePainting();
            }
            else if (source == SaveSource.Corrupt)
            {
                // Preserve the historical recovery file too. GameSave archives any bad generation before replacing it.
                if (Storage!.UserData.Read(PaintingKey) is {} bytes)
                    Storage.UserData.Write("manor/paintings-unreadable.bin", bytes);
                paintingError = "旧画册无法读取，已保留原文件";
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
        if (paintingBook?.Dirty != true || paintingSave == null) return;
        try
        {
            paintingSave.Write(paintingBook.Serialize());
            paintingBook.Dirty = false;
            paintingError = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            paintingError = "画册写入失败，稍后重试";
        }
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
