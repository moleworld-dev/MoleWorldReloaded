using System.Buffers.Binary;
using MoleWorld.Client.Tasks;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const string LevelBookmarkKey = "manor/home-level.bin";
    private int acknowledgedLevel;
    private ManorLevelWindow? levelWindow;
    private Page levelWindowOrigin;
    internal int? DisplayedManorLevel => page == Page.LevelUp ? levelWindow?.Level : null;

    private void ReadLevelBookmark()
    {
        levelWindow = null;
        acknowledgedLevel = Game.Level;
        if (estate != Estate.Home) return;
        if (Storage?.UserData.Read(LevelBookmarkKey) is { Length: 4 } bytes &&
            BinaryPrimitives.ReadInt32LittleEndian(bytes) is >= 1 and var saved && saved <= Game.Level)
            acknowledgedLevel = saved;
        else WriteLevelBookmark();
    }

    private void WriteLevelBookmark()
    {
        if (Storage == null) return;
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, acknowledgedLevel);
        try { Storage.UserData.Write(LevelBookmarkKey, bytes); }
        catch (IOException) { storageMessage = "升级提示的阅读进度暂未保存"; }
    }

    private void TryOpenLevelUp()
    {
        bool islandReady = page == Page.Island && acknowledgedLevel >= islandArrivalLevel && island?.CanPresentLevelUp == true;
        if (estate != Estate.Home || page != Page.Manor && !islandReady || acknowledgedLevel >= Game.Level ||
            editing || manorNotice != null || candyToDrop != 0 || mouseDown || finger != null) return;
        levelWindowOrigin = page;
        levelWindow = new(acknowledgedLevel + 1, animationTime, content, islandReady);
        page = Page.LevelUp;
    }

    private void DismissLevelUp()
    {
        if (levelWindow == null) return;
        acknowledgedLevel = levelWindow.Level;
        WriteLevelBookmark();
        levelWindow = null;
        page = levelWindowOrigin;
        TryOpenLevelUp();
        if (page != Page.LevelUp) PlayFarmSound(37);
    }
}
