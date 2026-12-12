using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Social;

internal sealed partial class ManorVisitsView
{
    private static readonly Rect WaterLele = new(430,648,194,48);
    private ASpriteSheet? waterTowerActor;
    private Rect? dropButton;
    private double flagSeconds, kettleSeconds = -1, rewardSeconds = -1;
    private string? returnWaterMessage;
    private string GuestKey => neighbor?.Key ?? (guest == VisitDestination.Lele ? "lele" : "silt");

    internal Vector2? WaterTowerPoint => dropButton is {} r ? new(r.X + r.Width / 2f,r.Y + r.Height / 2f) : null;
    internal bool Watering => kettleSeconds >= 0;

    private ASpriteSheet GetWaterTowerActor(ManorContent content)
    {
        if (waterTowerActor != null) return waterTowerActor;
        using var data = new MemoryStream(content.Data("WaterTowerActorMotion"),false);
        return waterTowerActor = ASpriteSheet.Load(data,content.Picture("WaterTowerActor"));
    }

    private void ResetGuestWatering()
    {
        dropButton = null;
        flagSeconds = 0;
        kettleSeconds = rewardSeconds = -1;
        returnWaterMessage = null;
    }

    private bool WaterFlagTap(Vector2 p, FarmGame game, DateTimeOffset now) =>
        dropButton is {} r && ManorHud.Inside(r,p) && TryWaterGuestTower(game,now);

    private bool TryWaterGuestTower(FarmGame game, DateTimeOffset now)
    {
        if (giftPage >= 0 || !dropButton.HasValue || !game.CanWaterNpcTower(GuestKey,now)) return false;
        dropButton = null;
        kettleSeconds = 0;
        return true;
    }

    private void UpdateGuestWatering(float dt, FarmGame game, DateTimeOffset now)
    {
        flagSeconds += dt;
        if (rewardSeconds >= 0)
        {
            rewardSeconds += dt;
            if (rewardSeconds >= 3) rewardSeconds = -1;
        }
        if (kettleSeconds < 0 || waterTowerActor == null) return;
        kettleSeconds += dt;
        // SweepSprite.playWaterTowerEffect calls the reward selector after three plays of 14956_kettle.
        if (kettleSeconds < 3 * waterTowerActor.DurationSeconds(6)) return;
        kettleSeconds = -1;
        int previous = game.GetWaterTower(now).Water;
        if (game.WaterNpcTower(GuestKey,now))
        {
            rewardSeconds = 0;
            int water = game.GetWaterTower(now).Water;
            string name = guest == VisitDestination.Lele ? "摩乐乐" : "丝尔特";
            returnWaterMessage = water > previous ? game.FormatMessage($"{name}也给你的水塔浇了水，当前水量 {water}/10") : null;
            if (water > previous) visitors.Record(guest,now);
            save();
        }
    }

    private void DrawGuestWatering(DrawingContext g, ManorHud hud, ManorContent content, FarmGame game, DateTimeOffset now)
    {
        dropButton = null;
        if (estate == null) return;
        Vector2 foot = estate.TowerFoot - camera;
        if (Watering)
        {
            // The kettle and the tower share the source scene's ASprite coordinate space.
            waterTowerActor!.Draw(g,6,kettleSeconds,foot.X + 12,foot.Y + 19);
            return;
        }
        if (rewardSeconds >= 0)
        {
            var xp = content.Picture("HudExperience");
            int center = (int)foot.X, top = (int)(foot.Y - 163 - 30 * rewardSeconds);
            g.DrawImage(xp,center - 48,top,xp.Width,xp.Height);
            hud.Text(g,"+2000",center - 45 + xp.Width,top + 5,22,new Color(9,91,112));
            if (returnWaterMessage != null)
            {
                int width = hud.TextWidth(returnWaterMessage,18);
                int left = (1024 - width) / 2;
                g.PushState();
                g.SetColor(new Color(58,39,24,218));
                g.FillRect(left - 12,696,width + 24,35);
                g.PopState();
                hud.Text(g,returnWaterMessage,left,701,18,Color.White);
            }
        }
        if (giftPage >= 0 || !game.CanWaterNpcTower(GuestKey,now)) return;
        var flag = content.Picture("ProductionFlag");
        var drop = content.Picture("WaterTowerVisitDrop");
        double lift = 35 * (1 - Math.Abs(flagSeconds % 2.4 / 1.2 - 1));
        // SweepSprite type 4 bottom anchor: -0.1 × 3 tile widths, +1.5 × 3 tile heights in Cocos coordinates.
        int cx = (int)Math.Round(foot.X - .3f * estate.Scene.TileWidth);
        int bottom = (int)Math.Round(foot.Y - 4.5f * estate.Scene.TileHeight - lift);
        Rect bounds = new(cx - flag.Width / 2,bottom - flag.Height,flag.Width,flag.Height);
        if (bounds.Intersects(EstateViewport)) dropButton = bounds;
        g.DrawImage(flag,bounds.X,bounds.Y);
        g.DrawImage(drop,cx - drop.Width / 2,(int)Math.Round(bottom - .6 * flag.Height - .5 * drop.Height));
    }
}
