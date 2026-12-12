using WindEngine.Graphics.Imaging;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private readonly Random putiRandom = new(97);
    private Walker? puti;
    private ASpriteSheet? putiSheet;
    private Image? putiFlag;
    internal bool PutiHasQuest => puti?.Prompt != null;
    private double putiGreetingEnd;
    internal int PutiGreetingSound { get; private set; }
    internal Vector2? PutiPromptWorld => puti is { Prompt: {} prompt } actor
        ? NpcPromptCenter(actor.Position, PutiPose, prompt)
        : null;
    internal Vector2? PutiTouchWorld => puti == null ? null : PutiPose.TouchCenter(puti.Position);
    internal Vector2? PutiQuestWorld => PutiHasQuest ? PutiTouchWorld : null;

    internal (Vector2 Foot, int Action, double Elapsed, bool Flip)? PutiActorPose
    {
        get
        {
            if (puti == null) return null;
            var pose = PutiPose;
            return (puti.Position, pose.Action, pose.Elapsed, pose.Flip);
        }
    }

    private NpcPose PutiPose
    {
        get
        {
            var actor = puti!;
            bool greeting = clock < putiGreetingEnd;
            int action = greeting ? 1 : actor.Back ? 2 : 0;
            double time = greeting ? putiSheet!.DurationSeconds(1) - (putiGreetingEnd - clock)
                : actor.From == actor.To ? 0 : actor.Clock;
            return new(putiSheet!, action, time, actor.Flip, !greeting, Loop: !greeting);
        }
    }

    private void UpdatePuti(ManorScene scene, FarmGame game, double dt, ManorContent content)
    {
        putiSheet ??= content.Actor("puti");
        putiFlag ??= content.Picture("HudQuest");
        bool hasQuest = game.ActiveQuest is {} quest && game.Level >= quest.TakeLevel;
        if (puti == null || game.IsWalkBlocked(puti.From))
        {
            puti = new Walker(ResidenceBornTile(scene, game, putiRandom), 1);
            putiGreetingEnd = 0;
        }
        UpdateNpcWalk(puti, scene, game, dt, putiRandom, clock < putiGreetingEnd);
        SetNpcPrompt(puti, hasQuest ? putiFlag : null);
        ordered.Add(puti);
    }

    internal bool GreetPuti(Vector2 world)
    {
        if (puti == null || !PutiPose.Hit(puti.Position, world)) return false;
        putiGreetingEnd = clock + putiSheet!.DurationSeconds(1);
        PutiGreetingSound = putiRandom.NextDouble() < .66 ? putiRandom.Next(168, 170) : 217;
        return true;
    }

}
