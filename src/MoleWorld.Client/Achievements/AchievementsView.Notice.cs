using WindEngine.Graphics.Drawing;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Achievements;

internal sealed partial class AchievementsView
{
    private readonly Queue<int> pendingNotices = new();
    private int activeNotice;
    private double noticeAge;

    internal void EnqueueNotice(int id)
    {
        if (id != activeNotice && !pendingNotices.Contains(id) && (islandRows == null ?
            Array.Exists(Items,item=>item.Id==id) : Array.Exists(islandRows,item=>item.Id==id)))
            pendingNotices.Enqueue(id);
    }

    internal void ClearNotices()
    {
        pendingNotices.Clear();
        activeNotice = 0;
        noticeAge = 0;
    }

    internal int UpdateNotices(double dt)
    {
        if (activeNotice != 0)
        {
            noticeAge += dt;
            if (noticeAge < 4) return 0;
            activeNotice = 0;
        }
        if (!pendingNotices.TryDequeue(out activeNotice)) return 0;
        noticeAge = 0;
        return activeNotice;
    }

    // UserInfoLayer.showAchievementMedalByAchievementID: and hideAchievementMedal.
    // The 205x100 menu slides from x=-205 to +2 within the userinfo node.
    private Rect NoticeBounds()
    {
        double visible = Math.Clamp(Math.Min(noticeAge, 4 - noticeAge) / .5, 0, 1);
        int x = IpadUi.Userinfo.X - 205 + (int)Math.Round(207 * visible);
        return new Rect(x, 768 - IpadUi.Userinfo.Y + 230, 205, 100);
    }

    internal int HitNotice(Vector2 point) =>
        activeNotice != 0 && NoticeBounds().Contains((int)point.X, (int)point.Y) ? activeNotice : 0;

    internal void DrawNotice(DrawingContext g, ManorHud hud, ManorContent content)
    {
        if (activeNotice == 0) return;
        art ??= new(content,islandRows != null);
        Rect panel = NoticeBounds();
        g.PushState();
        g.SetColorizeImages(false);
        art.Draw(g, "achievementShowBoard", panel.X, panel.Y);
        string badge = BadgeName(activeNotice);
        Rect source = art.Frames[badge];
        int w = (int)Math.Round(.75 * source.Width), h = (int)Math.Round(.75 * source.Height);
        art.Draw(g, badge, panel.X + 51 - w / 2, panel.Y + 55 - h / 2, w, h);
        art.Draw(g, "newMedalTitle", panel.X + 94, panel.Y + 44);
        g.PopState();
    }
}
