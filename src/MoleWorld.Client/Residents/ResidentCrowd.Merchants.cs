using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    // mainvillage_npc_asprite registers front, greeting and back consecutively for both actors.
    private sealed class Merchant(Tile tile, int front) : Walker(tile, 0)
    {
        internal readonly int Front = front;
        internal double GreetingStart, GreetingEnd;
    }

    private readonly Random masonRandom = new(98), oscarRandom = new(103);
    private Merchant? mason, oscar;
    private ASpriteSheet? socialNpcSheet;

    internal Vector2? MasonPromptWorld => PromptWorld(mason);
    internal Vector2? OscarPromptWorld => PromptWorld(oscar);
    internal Vector2? MasonTouchWorld => mason == null ? null : MerchantPose(mason).TouchCenter(mason.Position);
    internal Vector2? OscarHitCenter => oscar == null ? null : MerchantPose(oscar).TouchCenter(oscar.Position);
    internal Vector2? OscarFootWorld => oscar?.Position;
    internal int? OscarAction => oscar == null ? null : MerchantPose(oscar).Action;
    internal int? MasonAction => mason == null ? null : MerchantPose(mason).Action;

    private Vector2? PromptWorld(Merchant? actor) => actor?.Prompt is {} prompt
        ? NpcPromptCenter(actor.Position, MerchantPose(actor), prompt) : null;

    private NpcPose MerchantPose(Merchant actor)
    {
        if (clock < actor.GreetingEnd)
            return new(socialNpcSheet!, actor.Front + 1, clock - actor.GreetingStart, false, false, Loop: false);
        return new(socialNpcSheet!, actor.Back ? actor.Front + 2 : actor.Front,
            actor.From == actor.To ? 0 : actor.Clock, actor.Flip, true);
    }

    private ASpriteSheet SocialNpcSheet(ManorContent content)
    {
        if (socialNpcSheet != null) return socialNpcSheet;
        using var stream = new MemoryStream(content.Data("SocialLeleAnimation"), false);
        return socialNpcSheet = ASpriteSheet.Load(stream, content.Picture("SocialLeleSheet"));
    }

    private Merchant UpdateMerchant(Merchant? actor, int front, Random random, ManorScene scene, FarmGame game,
        double dt, ManorContent content, bool showPrompt)
    {
        SocialNpcSheet(content);
        if (actor == null || clock >= actor.GreetingEnd && game.IsWalkBlocked(actor.From))
            actor = new(ResidenceBornTile(scene, game, random), front);
        UpdateNpcWalk(actor, scene, game, dt, random, clock < actor.GreetingEnd);
        SetNpcPrompt(actor, showPrompt ? content.Picture("HudQuest") : null);
        ordered.Add(actor);
        return actor;
    }

    private bool GreetMerchant(Merchant? actor, Vector2 world)
    {
        // Actor.checkAreaTouched: only accepts the visible wandering sprite. During
        // setSayHello the original plays a one-shot on a copy and pauses its walk.
        if (actor == null || clock < actor.GreetingEnd || !MerchantPose(actor).Hit(actor.Position, world)) return false;
        actor.GreetingStart = clock;
        actor.GreetingEnd = clock + socialNpcSheet!.DurationSeconds(actor.Front + 1);
        return true;
    }

    internal bool TouchMason(Vector2 world, Action<int> playSound, Action visit)
    {
        if (!GreetMerchant(mason, world)) return false;
        playSound(masonRandom.Next(4) == 0 ? 205 : masonRandom.Next(170, 173));
        visit();
        return true;
    }

    internal bool TouchOscar(Vector2 world, Action<int> playSound, Action openReclaim)
    {
        if (!GreetMerchant(oscar, world)) return false;
        playSound(oscarRandom.Next(4) == 0 ? 145 : oscarRandom.Next(188, 191));
        openReclaim();
        return true;
    }

}
