using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private Walker? princess;
    private readonly Random princessRandom = new(94);
    private ASpriteSheet? princessSheet;
    private Image? xpIcon, clubQuestIcon;
    private readonly List<Walker> beneficiaries = [];
    private double greetingUntil;
    private int greeting, xpPerResident;
    internal bool PrincessOffersQuest { get; private set; }
    internal Vector2? PrincessPosition => princess?.Position;
    internal Vector2? PrincessHitCenter => princess == null ? null : PrincessPose.TouchCenter(princess.Position);
    internal Vector2? PrincessPromptWorld => princess?.Prompt is {} prompt ? NpcPromptCenter(princess.Position, PrincessPose, prompt) : null;

    private void UpdatePrincess(ManorScene scene, FarmGame game, double dt, DateTimeOffset now, ManorContent content, bool home)
    {
        princessSheet ??= content.Actor("princess");
        xpIcon ??= content.Picture("HudExperience");
        clubQuestIcon ??= content.Picture("HudQuest");
        bool greeting = clock < greetingUntil;
        if (princess == null || !greeting && game.IsWalkBlocked(princess.From))
            princess = new Walker(ResidenceBornTile(scene, game, princessRandom), 0);
        UpdateNpcWalk(princess, scene, game, dt, princessRandom, greeting);
        bool giftReady = game.PrincessGiftRemaining(now) == 0;
        PrincessOffersQuest = home && game.EventOpen(ManorEvent.Club) && game.CurrentEventQuest(ManorEvent.Club) is {} quest &&
            game.Level >= quest.Level;
        SetNpcPrompt(princess, giftReady ? xpIcon : PrincessOffersQuest ? clubQuestIcon : null);
        ordered.Add(princess);
    }

    internal bool PrincessHit(Vector2 world) => princess != null && PrincessPose.Hit(princess.Position, world);

    // Zero with a ready gift opens the original NO_MOLE_AROUND message. -1 denotes a regular greeting.
    internal int GreetPrincess(FarmGame game, int tileWidth, DateTimeOffset now)
    {
        if (princess == null || princessSheet == null || clock < greetingUntil) return -2;
        beneficiaries.Clear();
        int gained = -1;
        if (game.PrincessGiftRemaining(now) == 0)
        {
            float radius = game.PrincessRadiusInTileWidths * tileWidth;
            beneficiaries.AddRange(ordered.Where(walker => walker.ResidentId > 0 && walker.Candy?.Form == null &&
                    Vector2.DistanceSquared(walker.Position, princess.Position) < radius * radius)
                .OrderBy(walker => walker.ResidentId).Take(6));
            gained = game.ReceivePrincessGift(beneficiaries.Count, now);
            if (gained == 0) return 0;
            xpPerResident = gained / beneficiaries.Count;
            SetNpcPrompt(princess, PrincessOffersQuest ? clubQuestIcon : null);
        }
        greeting = gained > 0 ? 3 : 1;
        greetingUntil = clock + princessSheet.DurationSeconds(greeting);
        return gained;
    }

    private NpcPose PrincessPose
    {
        get
        {
            var walker = princess!;
            bool responding = clock < greetingUntil;
            int action = responding ? greeting : walker.Back ? 2 : 0;
            double elapsed = responding ? princessSheet!.DurationSeconds(greeting) - (greetingUntil - clock) :
                walker.From == walker.To ? 0 : walker.Clock;
            return new(princessSheet!, action, elapsed, !responding && walker.Flip, !responding, Loop: !responding);
        }
    }

    internal void DrawPrincessRewards(DrawingContext g, ManorHud hud, Vector2 camera)
    {
        if (clock >= greetingUntil || beneficiaries.Count == 0) return;
        int rise = (int)((princessSheet!.DurationSeconds(greeting) - (greetingUntil - clock)) * 20);
        foreach (var walker in beneficiaries)
        {
            Vector2 at = walker.Position - camera;
            g.DrawImage(xpIcon!, (int)at.X - 19, (int)at.Y - 78 - rise, 22, 22);
            hud.Text(g, $"+{xpPerResident}", at.X + 3, at.Y - 79 - rise, 19, ManorHud.Cream);
        }
    }
}
