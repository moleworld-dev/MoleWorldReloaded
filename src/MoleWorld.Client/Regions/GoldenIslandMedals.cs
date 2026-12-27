using WindEngine.Input;
using MoleWorld.Client.Achievements;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private readonly AchievementsView medalBook = new();
    private readonly Action<int> playUi;
    private Rect MedalRibbon => AtTopLeft(new(IpadUi.Userinfo.X + 282, 768 - IpadUi.Userinfo.Y, 59, 82));
    internal bool InMedalBook { get; private set; }
    internal int SelectedMedal => medalBook.SelectedId;

    private bool CanShowMedals => !HasIslandEditor && !InOnlineRewards && !InIslandStore && !InShellTreeWindow && !InShellTreeNotice && !boardFolded && !IsReadingStory && !InBranQuest && !ledgerOpen && !dailyOpen && !InApartment && !InRestaurant && openShop == null &&
        !game.Planting && game.PendingBuild == null && game.PendingDecor == null;

    private void UpdateMedalNotices(double dt)
    {
        if (InMedalBook || !CanShowMedals) return;
        foreach (var item in game.Achievements)
            if (game.AchievementNew(item.Id)) medalBook.EnqueueNotice(item.Id);
        int shown=medalBook.UpdateNotices(dt);
        if (shown!=0) game.ReadAchievement(shown);
    }

    private void OpenMedals(int id=0)
    {
        playUi(37);
        medalBook.Open(id);
        InMedalBook=true;
    }

    private void CloseMedals()
    {
        playUi(38);
        InMedalBook=false;
    }

    private bool MedalTap(Vector2 point)
    {
        if (InMedalBook)
        {
            if (medalBook.Tap(point)) CloseMedals();
            return true;
        }
        if (!CanShowMedals) return false;
        int selected=medalBook.HitNotice(point);
        if (selected==0) return false;
        OpenMedals(selected);
        return true;
    }

    internal bool MedalKey(KeyCode key)
    {
        if (InMedalBook)
        {
            if (medalBook.Key(key)) CloseMedals();
            return true;
        }
        if (key!=(KeyCode)'A' || !CanShowMedals) return false;
        OpenMedals();
        return true;
    }

    internal ManorListScroll? MedalList => InMedalBook ? medalBook.List : null;
}
