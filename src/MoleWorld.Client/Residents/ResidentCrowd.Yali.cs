using WindEngine.Graphics.Imaging;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private const int YaliFront = 0, YaliGreeting = 1, YaliBack = 2, YaliWave = 3, YaliFood = 4;
    private readonly Random yaliRandom = new(93);
    private Walker? yali;
    private ASpriteSheet? yaliSheet;
    private Image? yaliGiftFlag, yaliEventFlag;
    private bool yaliGiftReady, yaliEventReady;
    private int yaliGreetingAction;
    private double yaliGreetingStart, yaliGreetingEnd;

    internal Vector2? YaliFootWorld => yali?.Position;
    internal Vector2? YaliHitCenter => yali == null ? null : YaliPose.TouchCenter(yali.Position);
    internal Vector2? YaliPromptWorld => yali is { Prompt: {} prompt } actor ? NpcPromptCenter(actor.Position, YaliPose, prompt) : null;
    internal int? YaliAction => yali == null ? null : YaliClip;

    private int YaliClip => clock < yaliGreetingEnd ? yaliGreetingAction : yali!.Back ? YaliBack : YaliFront;
    private Image? YaliPrompt => yaliGiftReady ? yaliGiftFlag : yaliEventReady ? yaliEventFlag : null;

    private void UpdateYali(ManorScene scene, FarmGame game, double dt, DateTimeOffset now, ManorContent content)
    {
        yaliSheet ??= content.Actor("yali");
        yaliGiftFlag ??= content.Picture("YaliGiftPrompt");
        yaliEventFlag ??= content.Picture("HudQuest");
        yaliGiftReady = game.IsYaliGiftPromptReady(now);
        // The existing offline event enrolment supplies the timed event's availability.
        yaliEventReady = game.EventOpen(ManorEvent.Whale) && game.CurrentEventQuest(ManorEvent.Whale) is {} quest &&
            game.Level >= quest.Level;
        bool greeting = clock < yaliGreetingEnd;
        if (yali == null || !greeting && game.IsWalkBlocked(yali.From))
            yali = new Walker(ResidenceBornTile(scene, game, yaliRandom), 0);
        UpdateNpcWalk(yali, scene, game, dt, yaliRandom, greeting);
        SetNpcPrompt(yali, YaliPrompt);
        ordered.Add(yali);
    }

    internal bool TouchYali(Vector2 world, Action<int> playSound, Func<bool> beginGift, Action openEvent)
    {
        // Actor.checkAreaTouched uses the body's rectangle. Sprite-only prompts do not register a touch delegate.
        if (yali == null || !YaliPose.Hit(yali.Position, world)) return false;
        if (clock < yaliGreetingEnd) return true;

        if (beginGift())
        {
            yaliGiftReady = false;
            SetNpcPrompt(yali, YaliPrompt);
            StartYaliGreeting(YaliFood);
            playSound(21);
            return true;
        }

        int action = yaliRandom.Next(2) == 0 ? YaliWave : YaliGreeting;
        StartYaliGreeting(action);
        int sound = action == YaliWave ? yaliRandom.Next(2) == 0 ? 20 : 173 : yaliRandom.Next(100) switch
        {
            < 25 => 19,
            < 50 => 174,
            < 75 => 175,
            < 90 => 218,
            _ => 211,
        };
        playSound(sound);
        if (!yaliGiftReady && yaliEventReady) openEvent();
        return true;
    }

    private void StartYaliGreeting(int action)
    {
        yaliGreetingAction = action;
        yaliGreetingStart = clock;
        yaliGreetingEnd = clock + yaliSheet!.DurationSeconds(action);
    }

    private double YaliFrameTime => clock < yaliGreetingEnd ? clock - yaliGreetingStart :
        yali!.From == yali.To ? 0 : yali.Clock;

    private NpcPose YaliPose
    {
        get
        {
            bool greeting = clock < yaliGreetingEnd;
            // The one-shot uses an unflipped front-facing copy of the wandering sprite.
            return new(yaliSheet!, YaliClip, YaliFrameTime, !greeting && yali!.Flip, !greeting, Loop: !greeting);
        }
    }

}
