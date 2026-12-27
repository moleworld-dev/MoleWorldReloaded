using MoleWorld.Client.Profile;
using WindEngine.App.Storage;
using MoleWorld.Client.Social;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const string ProfileKey = "manor/profile.bin";
    private const string PraisesKey = "manor/praises.bin";
    private FriendProfile friends = new();
    private GameSave<FriendProfile>? friendsSave;
    private bool repairFriends;
    private PlayerPortraits portraits = null!;
    private PortraitBook portraitBook = null!;
    private NicknameEditor? nicknameEditor;
    private bool portraitDirty;
    private GameSave<PlayerPortraits.SavedProfile>? profileSave;
    internal int AvatarId => portraits.SelectedId;
    internal string Nickname => portraits.Nickname;

    private void LoadProfile()
    {
        portraits = new(content);
        profileSave = Storage?.UserData.OpenSave<PlayerPortraits.SavedProfile>(ProfileKey, portraits.Decode);
        if (profileSave != null && profileSave.Read(out var source) is {} saved)
        {
            portraits.Restore(saved);
            portraitDirty = source == SaveSource.Backup;
        }
        friendsSave = Storage?.UserData.OpenSave<FriendProfile>(PraisesKey, FriendProfile.Decode);
        if (friendsSave != null && friendsSave.Read(out var friendSource) is {} savedFriends)
        {
            friends = savedFriends;
            repairFriends = friendSource == SaveSource.Backup;
        }
        portraitBook = new(portraits, content, BeginNicknameEdit);
        if (portraitDirty || repairFriends)
        {
            storageMessage = "已从备份恢复个人资料";
            SaveProfile();
        }
    }

    private void BeginNicknameEdit()
    {
        if (nicknameEditor == null && portraitBook.NameEditBounds.Width > 0)
            nicknameEditor = new(UI, Fonts, portraitBook.NameEditBounds, portraits.DisplayNickname, AcceptVillagePointer);
    }

    private void BuildProfileControls()
    {
        portraitBook.AddControls(hud, dialogButtons, (area, name, action, focusable) =>
            AddDialogButton(dialogButtons, area, name, () =>
            {
                int previous = AvatarId;
                FinishPortraitInput(action(), previous);
            }, focusable));
        BindDialogBack(() => FinishPortraitInput(true, AvatarId));
    }

    private void FinishNicknameEdit(bool save)
    {
        if (nicknameEditor == null) return;
        var editor = nicknameEditor;
        nicknameEditor = null;
        if (save && editor.Text != portraits.DisplayNickname) portraitDirty |= portraits.Rename(editor.Text);
        editor.Dispose();
        if (save) SaveProfile();
    }

    private void OpenProfile()
    {
        portraitDirty |= portraits.Unlock(Game);
        portraitBook.Open();
        page = Page.Profile;
    }

    private void SaveProfile()
    {
        if (Storage == null) return;
        try
        {
            if (portraitDirty)
            {
                profileSave!.Write(portraits.Save());
                portraitDirty = false;
            }
            if (friends.Dirty || repairFriends)
            {
                friendsSave!.Write(friends.Save());
                repairFriends = false;
                friends.MarkSaved();
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            storageMessage = "个人资料写入失败，稍后重试";
        }
    }

    private void PraiseFriend(VisitDestination destination, DateTimeOffset now)
    {
        if (!friends.Praises.Give(destination, now)) return;
        if (destination is VisitDestination.Lele or VisitDestination.Summer or VisitDestination.Winter)
            friends.Visitors.Record(destination, now, FriendVisitors.Praised);
        PlayFarmSound(34);
        SaveProfile();
    }

    private void FinishPortraitInput(bool closed, int previous)
    {
        if (closed) page = Page.Manor;
        portraitDirty |= previous != portraits.SelectedId;
        SaveProfile();
    }
}
