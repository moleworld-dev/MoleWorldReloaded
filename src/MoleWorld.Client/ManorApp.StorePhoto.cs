using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using System.Runtime.InteropServices;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using StbImageWriteSharp;
using WindEngine;
using WindEngine.UI.Layout;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const int NoCameraFrame = 91000;
    private const int FrameListLeft = 70, FrameCellWidth = 209, FramePanelTop = 545;
    private static readonly int[] CameraFrames = [NoCameraFrame, .. ManorCatalog.Default.Items
        .Where(item => item.Type == 38).Select(item => item.Id).Order()];
    private Page cameraOrigin;
    private int cameraFrame = NoCameraFrame;
    private bool cameraFramesOpen;
    private readonly ManorListScroll cameraFrameList = new(new(0, FramePanelTop, Width, Height - FramePanelTop),
        90, orientation: UiOrientation.Horizontal);
    private double cameraOpenedAt;
    private double? cameraShutterTime;
    private DeviceImage? cameraPhoto;
    private ManorCameraResultView? cameraResult;
    private ResidentMessageBox? cameraNotice;
    private Rect CameraViewport => cameraOrigin == Page.Island ? IslandViewport : MapViewport;
    private Rect CameraControlsViewport => SafeUiViewport(CameraViewport);
    private Rect CameraFramesButton
    {
        get { Rect view = CameraControlsViewport; return new(view.X, view.Y + view.Height - 96, 122, 96); }
    }
    private Rect CameraBackButton
    {
        get { Rect view = CameraControlsViewport; return new(view.X + view.Width - 142, view.Y + view.Height - 104, 132, 104); }
    }
    private Rect CameraShutterButton
    {
        get { Rect view = CameraControlsViewport; return new(view.X + view.Width - 145, view.Y + 25, 91, 68); }
    }
    internal bool InStoreCamera => page == Page.Camera;
    internal bool CameraFramesOpen => cameraFramesOpen;
    internal int CameraFrameId => cameraFrame;
    internal bool CameraNoticeOpen => cameraNotice != null;
    internal bool CameraResultOpen => cameraResult != null;

    private void OpenStoreCamera()
    {
        cameraOrigin = page;
        cameraOpenedAt = animationTime;
        cameraFrame = NoCameraFrame;
        cameraFrameList.SetContentLength(CameraFrames.Length * FrameCellWidth + 2 * FrameListLeft);
        cameraFrameList.SetButtons(CameraFrames.Select((id, index) => new ManorListButton(
            new(FrameListLeft + index * FrameCellWidth, FramePanelTop, FrameCellWidth, Height - FramePanelTop),
            id == NoCameraFrame ? "无相框" : ManorCatalog.Default.FindItem(id)!.Name, point =>
            {
                if (point.X >= FrameListLeft && point.X < Width - FrameListLeft) ChooseCameraFrame(id);
            })));
        cameraFrameList.ScrollTo(0);
        cameraFramesOpen = false;
        page = Page.Camera;
        PlayFarmSound(37);
    }

    private void OpenCameraFrames()
    {
        int level = CatalogItem.ClubLevelRequirement(1);
        if (Game.Level < level)
            cameraNotice = ResidentMessageBox.Notice(content.Format($"庄园达到 {level} 级后可以打开相框栏。"));
        else cameraFramesOpen = true;
    }

    private void ChooseCameraFrame(int id)
    {
        int level = ManorCatalog.Default.FindItem(id)?.OfflineLevel ?? 0;
        if (id != NoCameraFrame && Game.Level < level)
            cameraNotice = ResidentMessageBox.Notice(content.Format($"这款相框需要庄园达到 {level} 级。"));
        else cameraFrame = id;
    }

    private void TripCameraShutter()
    {
        cameraShutterTime = animationTime;
        PlayFarmSound(CameraShutterSound);
    }

    private void CloseCameraResult()
    {
        if (cameraResult != null) PlayFarmSound(38);
        cameraResult = null;
        cameraPhoto?.Dispose();
        cameraPhoto = null;
    }

    private void CaptureCameraPhoto(DrawingContext viewfinder)
    {
        cameraShutterTime = null;
        cameraFrame = NoCameraFrame;
        bool archived = false;
        if (Storage != null)
        {
            try
            {
                var driver = Render.GraphicsDriver;
                var frame = viewfinder.DestImage!;
                int stride = frame.GetWidth();
                var source = new int[stride * frame.GetHeight()];
                driver.GetImageData(frame, source);
                var pixels = source;
                if (stride != Width || frame.GetHeight() != Height)
                {
                    // The original photo and its frame use the same centered 4:3 composition.
                    int left = (int)viewfinder.TransX, top = (int)viewfinder.TransY;
                    pixels = new int[Width * Height];
                    for (int y = 0; y < Height; y++)
                        source.AsSpan((top + y) * stride + left, Width).CopyTo(pixels.AsSpan(y * Width, Width));
                }
                using var png = new MemoryStream();
                new ImageWriter().WritePng(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(),
                    Width, Height, ColorComponents.RedGreenBlueAlpha, png);
                cameraPhoto = driver.CreateImage(Width, Height);
                driver.SetImageData(cameraPhoto, pixels);
                var album = Storage.UserData;
                const string latest = "manor/photos/latest.png";
                // Migrate the single photo written by versions before the album existed.
                const string version = "manor/photos/album-version";
                if (album.Read(version) == null)
                {
                    if (album.Read(latest) is { Length: > 0 } previous)
                        album.Write("manor/photos/before-album.png", previous);
                    album.Write(version, [1]);
                }
                var bytes = png.GetBuffer().AsSpan(0, (int)png.Length);
                string name = FormattableString.Invariant($"manor/photos/{CurrentTime.UtcDateTime:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.png");
                album.Write(name, bytes);
                archived = true;
                album.Write(latest, bytes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                if (archived) cameraNotice = ResidentMessageBox.Notice("照片已存入相册，最新照片副本未能更新。");
            }
        }
        if (archived)
        {
            cameraResult = new(cameraPhoto!);
            return;
        }
        CloseCameraResult();
        cameraNotice = ResidentMessageBox.Notice("无法保存庄园照片，请检查照片目录和可用空间。");
    }

    private void DragStoreCamera(Vector2 point)
    {
        if (cameraNotice != null || cameraResult != null || cameraShutterTime.HasValue || !ManorHud.Inside(CameraViewport, pressPoint) ||
            !drag && Vector2.DistanceSquared(pressPoint, point) < 49) return;
        drag = true;
        if (cameraFramesOpen) return;
        if (cameraOrigin == Page.Island)
        {
            island!.PanCameraWorld(point - islandPointer);
            islandPointer = point;
        }
        else camera = ClampCamera(pressCamera + (pressPoint - point) / ManorZoom);
    }

    private void KeyStoreCamera(KeyCode key)
    {
        if (cameraNotice != null) { if (cameraNotice.Key(key).HasValue) cameraNotice = null; return; }
        if (cameraResult != null) return;
        if (cameraShutterTime.HasValue) return;
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (cameraFramesOpen) cameraFramesOpen = false;
            else page = cameraOrigin;
            return;
        }
        if (key == (KeyCode)'F') { if (cameraFramesOpen) cameraFramesOpen = false; else OpenCameraFrames(); return; }
        if (cameraFramesOpen)
        {
            if (key is KeyCode.Left or KeyCode.Right)
            {
                int index = Math.Clamp(Array.IndexOf(CameraFrames, cameraFrame) + (key == KeyCode.Left ? -1 : 1), 0, CameraFrames.Length - 1);
                ChooseCameraFrame(CameraFrames[index]);
                cameraFrameList.ScrollTo(index * FrameCellWidth - (Width - FrameCellWidth) / 2 + FrameListLeft);
            }
            else if (key is KeyCode.Return or KeyCode.Space) cameraFramesOpen = false;
        }
        else if (key is KeyCode.Return or KeyCode.Space) TripCameraShutter();
    }
}
