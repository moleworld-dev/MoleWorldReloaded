using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private sealed class CouponDrop(Tile? tile, int id, double start)
    {
        internal readonly Tile? Site = tile;
        internal readonly int Id = id;
        internal readonly double Start = start;
        internal double FlyAt = start + .1 + 1.4 + 3;
        internal Vector2? FlyFrom;
        internal bool Finished(double t) => t >= FlyAt + .5;
    }

    private readonly List<CouponDrop> couponDrops = [];
    private void OnCouponHarvested(Tile site, int id) => couponDrops.Add(new(site, id, animationTime));

    private void ShowLevelGiftCoupons(ManorLevelGift gift)
    {
        // ActionLevelLayer passes the same village-layer screen center to CouponAnimation for every jade.
        for (int i = 0; i < gift.Coupons; i++) couponDrops.Add(new(null, gift.CouponId, animationTime));
    }

    private Vector2 CouponPosition(CouponDrop drop)
    {
        float age = (float)Math.Clamp(animationTime - drop.Start - .1, 0, 1.4);
        float left = 0, length = .8f, dx = 32, height = 48;
        if (age > .8f) { left = 32; age -= .8f; length = .4f; dx = 16; height = 24; }
        if (age > length) { left = 48; age -= .4f; length = .2f; dx = 8; height = 12; }
        float t = Math.Clamp(age / length, 0, 1);
        var origin = drop.Site is {} site
            ? ToScreen(site) + new Vector2(drop.Id == ManorCoupons.LastId ? 0 : -35, -28)
            : new Vector2(Width / 2f, Height / 2f);
        var position = origin + new Vector2(left + dx * t, -4 * height * t * (1 - t));
        if (animationTime < drop.FlyAt) return position;
        drop.FlyFrom ??= position;
        return Vector2.Lerp(drop.FlyFrom.Value, new(390, 68), (float)Math.Clamp((animationTime - drop.FlyAt) / .5, 0, 1));
    }

    private void DrawCouponDrops(DrawingContext graphics, bool giftsOnly = false)
    {
        foreach (var drop in couponDrops)
        {
            if (giftsOnly && drop.Site.HasValue) continue;
            Vector2 p = CouponPosition(drop);
            content.DrawCoupon(graphics, drop.Id, new((int)p.X - 24, (int)p.Y - 26, 48, 52));
        }
    }

    private CouponDrop? PickCouponDrop(Vector2 p)
    {
        for (int i = couponDrops.Count - 1; i >= 0; i--)
        {
            var drop = couponDrops[i];
            Vector2 point = CouponPosition(drop);
            if (animationTime >= drop.FlyAt || Math.Abs(p.X - point.X) > 24 || Math.Abs(p.Y - point.Y) > 26) continue;
            return drop;
        }
        return null;
    }

    private bool TouchCouponDrop(Vector2 p)
    {
        if (PickCouponDrop(p) is not {} drop) return false;
        drop.FlyFrom = CouponPosition(drop);
        drop.FlyAt = animationTime;
        return true;
    }
}
