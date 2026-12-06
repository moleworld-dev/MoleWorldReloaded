using MoleWorld.Client.Profile;
using MoleWorld.Client.Social;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const string ProfileKey = "manor/profile.bin";
    private const string PraisesKey = "manor/praises.bin";
    private readonly FriendProfile friends = new();
    private PlayerPortraits portraits = null!;
    private PortraitBook portraitBook = null!;
    private NicknameEditor? nicknameEditor;
    private bool portraitDirty;
    internal int AvatarId => portraits.SelectedId;
    internal string Nickname => portraits.Nickname;

    private void LoadProfile()
    {
        portraits = new(content);
        if (Storage?.UserData.Read(ProfileKey) is {} saved) portraits.Restore(saved);
        if (Storage?.UserData.Read(PraisesKey) is {} likes) friends.Restore(likes);
        portraitBook = new(portraits, content, BeginNicknameEdit);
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
                Storage.UserData.Write(ProfileKey, portraits.Save());
                portraitDirty = false;
            }
            if (friends.Dirty)
            {
                Storage.UserData.Write(PraisesKey, friends.Save());
                friends.MarkSaved();
            }
        }
        catch (IOException) { storageMessage = "个人资料写入失败，稍后重试"; }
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
