using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Scenery;

internal sealed partial class ManorScenery
{
    internal enum InteractionResult { None, Started, Playing }

    private readonly record struct PlacedInteraction(int Id, bool Flipped, Binding Motion, ASpriteSheet Sheet,
        double Started, double Ends);

    private readonly Dictionary<int, Binding> interactions = [];
    private readonly Dictionary<int, Binding> residentInteractions = [];
    // A finished interaction still carries the new start time for this instance's idle loop.
    private readonly Dictionary<Tile, PlacedInteraction> placedInteractions = [];
    private FarmGame? interactionGame;
    private long interactionLayout;

    internal void UpdatePlacedInteractions(FarmGame game)
    {
        if (interactionGame != game)
        {
            placedInteractions.Clear();
            placedLadybugs.Clear();
            ResetSnapshot();
            atmosphere.Clear();
            songbirds.Clear();
            interactionGame = game;
            interactionLayout = game.LayoutRevision;
            return;
        }

        if (interactionLayout == game.LayoutRevision) return;
        interactionLayout = game.LayoutRevision;
        foreach (var (site, bird) in songbirds)
            if (game.GetStructureId(site) != SongbirdId || game.IsFlipped(site) != bird.Flipped) songbirds.Remove(site);
        foreach (var (site, mist) in atmosphere)
            if (game.GetStructureId(site) != mist.Id || game.IsFlipped(site) != mist.Mirrored ||
                game.GetLand(site) != LandStage.Ready) atmosphere.Remove(site);
        foreach (var (site, bug) in placedLadybugs)
            if (game.GetStructureId(site) != bug.Id || game.IsFlipped(site) != bug.Mirrored)
                placedLadybugs.Remove(site);
        foreach (var (site, playback) in placedInteractions)
            if (game.GetStructureId(site) != playback.Id || game.IsFlipped(site) != playback.Flipped ||
                game.GetLand(site) != LandStage.Ready) placedInteractions.Remove(site);
    }

    internal bool HasPlacedInteraction(int id) => interactions.ContainsKey(id);

    internal InteractionResult TryPlayPlacedInteraction(FarmGame game, Tile site, double time)
        => TryPlayPlacedInteraction(game, site, time, interactions, out _);

    internal double? TryPlayResidentPlacedInteraction(FarmGame game, Tile site, double time)
        => TryPlayPlacedInteraction(game, site, time, residentInteractions, out double ends) == InteractionResult.None
            ? null : ends;

    internal void CancelResidentPlacedInteraction(FarmGame game, Tile site)
    {
        if (interactionGame == game && placedInteractions.TryGetValue(site, out var clip) && residentInteractions.ContainsKey(clip.Id))
            placedInteractions.Remove(site);
    }

    private InteractionResult TryPlayPlacedInteraction(FarmGame game, Tile site, double time,
        Dictionary<int, Binding> bindings, out double ends)
    {
        ends = time;
        site = game.ResolveSite(site);
        int id = game.GetStructureId(site);
        if (!bindings.TryGetValue(id, out var motion) || game.GetLand(site) != LandStage.Ready)
            return InteractionResult.None;

        UpdatePlacedInteractions(game);
        if (placedInteractions.TryGetValue(site, out var playback) && time < playback.Ends)
        {
            ends = playback.Ends;
            return InteractionResult.Playing;
        }

        var sheet = Sheet(motion.Sheet);
        if (motion.Action < 0 || motion.Action >= sheet.ActionCount) return InteractionResult.None;
        double duration = sheet.DurationSeconds(motion.Action);
        if (duration <= 0) return InteractionResult.None;

        ends = time + duration;
        placedInteractions[site] = new(id, game.IsFlipped(site), motion, sheet, time, ends);
        return InteractionResult.Started;
    }

    internal bool TryDrawPlacedInteraction(DrawingContext graphics, CatalogItem item, ArtRegion art, Rect screen,
        Tile site, bool flip, double time)
    {
        if (!placedInteractions.TryGetValue(site, out var playback) || playback.Id != item.Id || time >= playback.Ends)
            return false;
        var motion = playback.Motion;
        if (motion.Overlay) graphics.DrawImageMirror(content.Picture(art.Id), screen, art.Source, flip);
        float scale = motion.Overlay ? 1 : PlacedMotionScale(item);
        var origin = PlacedMotionOrigin(screen, PlacedFootX(item, screen), motion, scale, flip);
        playback.Sheet.Draw(graphics, motion.Action, time - playback.Started, origin.X, origin.Y, scale, flipX: flip, loop: false);
        return true;
    }

    internal double PlacedIdleStart(Tile site, int id, double time, double defaultStart) =>
        placedInteractions.TryGetValue(site, out var playback) && playback.Id == id && time >= playback.Ends
            ? playback.Ends : defaultStart;

    internal (double Started, double Ends)? PlaybackAt(Tile site) =>
        placedInteractions.TryGetValue(site, out var playback) ? (playback.Started, playback.Ends) : null;
}
