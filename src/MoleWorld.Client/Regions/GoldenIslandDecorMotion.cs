using WindEngine.Graphics.Drawing;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Client.Animation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private sealed record DecorClip(string Sheet, string Metadata, int Action, Vector2 Origin, bool Overlay, int? TouchAction);
    private Dictionary<int, DecorClip>? decorClips;
    private readonly Dictionary<string, ASpriteSheet> islandDecorSheets = [];
    private readonly Dictionary<IslandEditTarget, (bool Flipped, double Start, double End)> decorPlayback = [];

    private Dictionary<int, DecorClip> LoadIslandDecorClips()
    {
        using var file = JsonDocument.Parse(content.Data("IslandDecorMotion"));
        var clips = new Dictionary<int, DecorClip>();
        foreach (var pair in file.RootElement.EnumerateObject())
        {
            var row = pair.Value;
            clips.Add(int.Parse(pair.Name, CultureInfo.InvariantCulture), new(
                row.GetProperty("sheet").GetString()!, row.GetProperty("metadata").GetString()!,
                row.GetProperty("action").GetInt32(), new(row.GetProperty("ox").GetSingle(), row.GetProperty("oy").GetSingle()),
                row.GetProperty("overlay").GetBoolean(),
                row.TryGetProperty("touchAction", out var touch) ? touch.GetInt32() : null));
        }
        return clips;
    }

    private ASpriteSheet IslandDecorSheet(DecorClip clip)
    {
        if (!islandDecorSheets.TryGetValue(clip.Sheet, out var sheet))
        {
            using var metadata = new MemoryStream(content.Data(clip.Metadata), false);
            sheet = ASpriteSheet.Load(metadata, content.Picture(clip.Sheet));
            islandDecorSheets.Add(clip.Sheet, sheet);
        }
        return sheet;
    }

    private bool DrawDecorMotion(DrawingContext graphics, IslandEditImage image, Rect bounds, bool flip, float scale = 1f,
        bool preview = false)
    {
        if (!(decorClips ??= LoadIslandDecorClips()).TryGetValue(image.Target.Id, out var clip)) return false;
        var sheet = IslandDecorSheet(clip);
        int action = clip.Action;
        double elapsed = animation;
        bool loop = true;
        if (!preview && decorPlayback.TryGetValue(image.Target, out var playback) && playback.Flipped == flip)
        {
            if (animation < playback.End && clip.TouchAction is int touch)
            {
                action = touch;
                elapsed -= playback.Start;
                loop = false;
            }
            else elapsed -= playback.End;
        }
        if (action == clip.Action && image.Target.Id == 14512 && IsNightEffectsEnabled?.Invoke() == true &&
            Scenery.ManorNight.Stage(DateTimeOffset.FromUnixTimeSeconds(Now())) >= 0)
        {
            sheet = IslandDecorSheet(new("Scenery_night_owl", "Scenery_night_owlMotion", 0, default, false, null));
            action = 0;
        }
        if (clip.Overlay)
        {
            var picture = content.Picture(image.Art);
            graphics.DrawImageMirror(picture, bounds, new(0, 0, picture.Width, picture.Height), flip);
        }
        float x = bounds.X + (flip ? bounds.Width - clip.Origin.X * scale : clip.Origin.X * scale);
        sheet.Draw(graphics, action, elapsed, x, bounds.Y + clip.Origin.Y * scale, scale, flip, loop);
        return true;
    }

    private void PlayDecorTouch(IslandEditImage image)
    {
        var decor = game.Decor(image.Target.Id);
        if (!string.IsNullOrEmpty(decor.Music)) PlayDecorSound?.Invoke(decor.Music);
        if (!(decorClips ??= LoadIslandDecorClips()).TryGetValue(decor.Id, out var clip) || clip.TouchAction is not int touch)
            return;
        if (decorPlayback.TryGetValue(image.Target, out var previous) && previous.Flipped == image.Flipped &&
            animation < previous.End) return;
        var sheet = IslandDecorSheet(clip);
        decorPlayback[image.Target] = (image.Flipped, animation, animation + sheet.DurationSeconds(touch));
    }

    private void PruneDecorPlayback()
    {
        foreach (var (target, playback) in decorPlayback)
            if (!game.State.Decor.Any(item => item.Id == target.Id && item.Site == target.Site && item.Flipped == playback.Flipped))
                decorPlayback.Remove(target);
    }
}
