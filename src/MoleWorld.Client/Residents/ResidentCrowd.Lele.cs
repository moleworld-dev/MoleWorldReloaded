using WindEngine.Graphics.Imaging;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private readonly Random leleRandom = new(24001);
    private Walker? lele;
    private ASpriteSheet? leleOrdinary, leleHero;
    private Image? leleGiftFlag;
    private bool leleReady, lelePresenting, leleGiftOpen;
    private double leleGreetingEnd;
    internal Vector2? LeleHitCenter => lele == null ? null : LelePose.TouchCenter(lele.Position);
    internal void CloseLeleGift() => leleGiftOpen = false;

    private void UpdateLele(ManorScene scene, FarmGame game, double dt, DateTimeOffset now, ManorContent content)
    {
        if (leleOrdinary == null)
        {
            using var normal = new MemoryStream(content.Data("ResortLeleMotion"), false);
            leleOrdinary = ASpriteSheet.Load(normal, content.Picture("ResortLele"));
            leleHero = SocialNpcSheet(content);
            leleGiftFlag = content.Picture("WaterTower_lelegift");
        }
        if (lele == null || game.IsWalkBlocked(lele.From))
            lele = new Walker(ResidenceBornTile(scene, game, leleRandom), 1);
        leleReady = game.CanClaimTutorialLeleGift || game.CanClaimLeleGift(now);
        UpdateNpcWalk(lele, scene, game, dt, leleRandom, leleReady && !leleGiftOpen || clock < leleGreetingEnd);
        SetNpcPrompt(lele, leleReady && !leleGiftOpen && !(clock < leleGreetingEnd && lelePresenting) ? leleGiftFlag : null);
        ordered.Add(lele);
    }

    internal bool GreetLele(Vector2 world)
    {
        if (lele == null || clock < leleGreetingEnd || !LelePose.Hit(lele.Position, world)) return false;
        lelePresenting = leleReady;
        leleGiftOpen = leleReady;
        leleGreetingEnd = clock + (leleReady ? leleHero!.DurationSeconds(0) : leleOrdinary!.DurationSeconds(1));
        if (lelePresenting) SetNpcPrompt(lele, null);
        return true;
    }

    private NpcPose LelePose
    {
        get
        {
            var walker = lele!;
            bool greeting = clock < leleGreetingEnd;
            bool hero = greeting ? lelePresenting : leleReady && !leleGiftOpen;
            var sheet = hero ? leleHero! : leleOrdinary!;
            int clip = hero ? greeting && lelePresenting ? 0 : 1 : greeting ? 1 : walker.Back ? 2 : 0;
            double elapsed = greeting ? sheet.DurationSeconds(clip) - (leleGreetingEnd - clock)
                : hero ? clock : walker.From == walker.To ? 0 : walker.Clock;
            // The social sheets retain the ASprite origin. Offset each pose to its painted shadow.
            int groundX = hero && clip == 1 ? 2 : -1;
            Vector2 drawOffset = new(walker.Flip ? groundX : -groundX, hero ? -58 : -50);
            return new(sheet, clip, elapsed, walker.Flip, !hero && !greeting, drawOffset, !greeting);
        }
    }

}
