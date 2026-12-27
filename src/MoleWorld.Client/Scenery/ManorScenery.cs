using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Scenery;

internal sealed partial class ManorScenery
{
    private sealed record Binding(string Sheet, int Action, bool Overlay, float X, float Y);
    private sealed record WaterActor(string Sheet, int Action, float X, float Y, bool Flip);
    private sealed record StoreLayout(Vector2 Position, float Scale, Vector2 AnimationPosition, float AnimationScale);
    private static readonly StoreLayout DefaultStoreLayout = new(Vector2.Zero, 1, Vector2.Zero, 1);

    private readonly ManorContent content;
    private readonly Dictionary<string, Binding> objects = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Binding> placed = [];
    private readonly Dictionary<string, string> backgrounds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ASpriteSheet> opened = new(StringComparer.Ordinal);
    private readonly List<WaterActor> water = [];
    private Dictionary<int, StoreLayout>? storeLayouts;
    private readonly Dictionary<int, Binding> storeAnimations = [];
    private readonly Dictionary<int, Binding> displayActions = [];
    private ASpriteSheet? storePrincess;
    private ManorHouseSmoke? snapshotSmoke;

    internal ManorScenery(ManorContent content, int? wildlifeSeed = null)
    {
        this.content = content;
        wildlifeRandom = wildlifeSeed.HasValue ? new Random(wildlifeSeed.Value) : Random.Shared;
        using var doc = JsonDocument.Parse(content.Data("Scenery_presentation"));
        var root = doc.RootElement;
        static Binding ReadBinding(JsonElement e) => new(e.GetProperty("sheet").GetString()!, e.GetProperty("action").GetInt32(),
            e.GetProperty("overlay").GetBoolean(), e.GetProperty("ox").GetSingle(), e.GetProperty("oy").GetSingle());
        foreach (var p in root.GetProperty("objects").EnumerateObject()) objects.Add(p.Name, ReadBinding(p.Value));
        foreach (var p in root.GetProperty("placed").EnumerateObject()) placed.Add(int.Parse(p.Name, CultureInfo.InvariantCulture), ReadBinding(p.Value));
        if (root.TryGetProperty("interactions", out var interactionBindings))
            foreach (var entry in interactionBindings.EnumerateObject())
                interactions.Add(int.Parse(entry.Name, CultureInfo.InvariantCulture), ReadBinding(entry.Value));
        if (root.TryGetProperty("residentInteractions", out var residentInteractionBindings))
            foreach (var entry in residentInteractionBindings.EnumerateObject())
                residentInteractions.Add(int.Parse(entry.Name, CultureInfo.InvariantCulture), ReadBinding(entry.Value));

        LoadStoreMotion();
        foreach (var p in root.GetProperty("cleanBackgrounds").EnumerateObject())
            backgrounds.Add(p.Name, "Scenery_" + p.Value.GetString());

        foreach (var e in root.GetProperty("water").EnumerateArray())
            water.Add(new(e.GetProperty("sheet").GetString()!, e.GetProperty("action").GetInt32(),
                e.GetProperty("x").GetSingle(), e.GetProperty("y").GetSingle(), e.GetProperty("flip").GetBoolean()));
    }

    private ASpriteSheet Sheet(string name)
    {
        if (opened.TryGetValue(name, out var sheet)) return sheet;
        string id = "Scenery_" + name;
        string suffix = name == "night_owl" || name.StartsWith("store_", StringComparison.Ordinal) ? "Motion" : "_data";
        using var metadata = new MemoryStream(content.Data(id + suffix), writable: false);
        sheet = ASpriteSheet.Load(metadata, content.Picture(id));
        opened.Add(name, sheet);
        return sheet;
    }

    internal void ResetSnapshot()
    {
        snapshotLadybugs.Clear();
        snapshotSmoke?.Clear();
    }

    // The same archived buildings appear on playable seasonal maps and on visits.
    internal void DrawSnapshot(DrawingContext g, SceneSprite sprite, Vector2 camera, Rect view, double time, ManorNight? night = null)
    {
        Rect original = sprite.Bounds;
        original.X -= (int)MathF.Round(camera.X);
        original.Y -= (int)MathF.Round(camera.Y);
        Rect screen = original;
        // The archive stores first-grade bounds even for upgraded houses. Keep the
        // foot and moving child fixed when fitting a taller roof and its chimney.
        var upgrade = sprite.Grade > 0 ? content.Catalog.Structure(sprite.ObjectId, sprite.Grade) : null;
        if (upgrade is {} body)
        {
            screen.X += (int)MathF.Round((original.Width - body.Source.Width) * sprite.Anchor);
            screen.Y += original.Height - body.Source.Height;
            screen.Width = body.Source.Width;
            screen.Height = body.Source.Height;
        }
        bool ladybug = IsLadybug(sprite.ObjectId);
        var visible = ladybug ? new Rect(screen.X - 20, screen.Y - 48, screen.Width + 40, screen.Height + 48) : screen;
        if (!visible.Intersects(view)) return;
        if (night is { Active: true } && night.Object(g, sprite.ObjectId, sprite.Grade, screen, sprite.Flip,
            sprite.Flip ? 1 - sprite.Anchor : sprite.Anchor, -2 - sprite.Index)) return;

        if (!objects.TryGetValue(sprite.ImageId, out var motion) || motion.Overlay)
        {
            var image = content.Picture(upgrade?.Id ?? backgrounds.GetValueOrDefault(sprite.ImageId, sprite.ImageId));
            g.DrawImageMirror(image, screen, upgrade?.Source ?? new Rect(0, 0, image.Width, image.Height), sprite.Flip);
        }
        if (motion != null)
        {
            float x = original.X + (sprite.Flip ? original.Width - motion.X : motion.X);
            DrawMotion(g, motion, x, original.Y + motion.Y, 1, sprite.Flip, time, sprite.ObjectId == 14512 ? night : null);
        }
        if (ladybug) DrawSnapshotLadybug(g, sprite, screen, time);
        if (sprite.Grade > 0 && FarmGame.IsResidence(sprite.ObjectId))
        {
            snapshotSmoke ??= new(g.Context, content.Picture("Scenery_house_smoke"));
            snapshotSmoke.Draw(g, sprite.Site, sprite.ObjectId, sprite.Grade, sprite.Flip, screen, time);
        }
    }

    internal bool TryDrawPlaced(DrawingContext graphics, CatalogItem item, ArtRegion art, Rect screen, bool flip,
        double time, ManorNight? owlClock, Tile? placedSite)
    {
        if (!placed.TryGetValue(item.Id, out var motion) && !displayActions.TryGetValue(item.Id, out motion)) return false;
        float footX = PlacedFootX(item, screen);
        float scale = 1;
        Vector2 origin;
        if (motion.Overlay)
        {
            graphics.DrawImageMirror(content.Picture(art.Id), screen, art.Source, flip);
            // The moving child is attached to the tile footprint. The mill changes
            // its base art on upgrade, while the child keeps that same world anchor.
            float x = footX + 30 * (item.SizeY - item.SizeX);
            origin = new(screen.X + (flip ? screen.Width - x : x), screen.Y + screen.Height - 15 * (item.SizeX + item.SizeY));
        }
        else
        {
            scale = PlacedMotionScale(item);
            origin = PlacedMotionOrigin(screen, footX, motion, scale, flip);
        }
        DrawMotion(graphics,motion,origin.X,origin.Y,scale,flip,time,owlClock);
        if (item.Id == SongbirdId && placedSite is {} birdSite)
            DrawSongbirdNotes(graphics, birdSite, origin, flip, time);
        // These three objects use an ASprite parent. Smoke travels with its origin on either facing.
        if (placedSite is {} tile && item.Id is 14203 or 14204 or 14223)
            DrawMist(graphics, tile, item.Id, flip, origin + (flip ? new Vector2(-20, -70) : new Vector2(-2, -75)), 1, time);
        return true;
    }

    // The live rabbit's map node has a 1.2 scale for both of its clips.
    private static float PlacedMotionScale(CatalogItem item) => item.Id == 14524 ? 1.2f : 1;

    private static float PlacedFootX(CatalogItem item, Rect screen) => screen.Width *
        (item.SizeX > 0 && item.SizeY > 0 ? item.SizeX / (float)(item.SizeX + item.SizeY) : .5f);

    private static Vector2 PlacedMotionOrigin(Rect screen, float footX, Binding motion, float scale, bool flip)
    {
        float x = footX + (motion.X - footX) * scale;
        float y = screen.Height + (motion.Y - screen.Height) * scale;
        return new(screen.X + (flip ? screen.Width - x : x), screen.Y + y);
    }

    internal bool DrawStoreActor(DrawingContext g, int id, Vector2 center, int firstFrameHeight, float scale, double elapsed)
    {
        if (!placed.TryGetValue(id, out var actor) || actor.Overlay) return false;
        // StableAnimation 0xF8ACC attaches a looping actor at two thirds of its first-frame height.
        Sheet(actor.Sheet).Draw(g, actor.Action, elapsed, center.X,
            center.Y + (int)(firstFrameHeight * 2f / 3f) * scale, scale);
        return true;
    }

    internal bool TryDrawStoreProduct(DrawingContext g, CatalogItem item, Rect box, double elapsed, bool shelfCell, bool night)
    {
        var actor = storeAnimations.GetValueOrDefault(item.Id) ?? placed.GetValueOrDefault(item.Id);
        if (actor == null && item.Id != FarmGame.PrincessVillaId) return false;
        var layout = storeLayouts!.GetValueOrDefault(item.Id, DefaultStoreLayout);
        Vector2 center = new Vector2(box.X + box.Width * .5f, box.Y + box.Height * .5f) + layout.Position;
        if (actor == null || actor.Overlay)
        {
            // The store obtains the underlying static body, including its original transparent margins.
            if (content.Catalog.World(item.Id) is not {} art) return false;
            float ratio = Math.Max(art.Source.Width / (float)box.Width, art.Source.Height / (float)box.Height);
            float scale = layout.Scale;
            if (shelfCell && ratio > .9f) scale *= .85f / ratio;
            else if (!shelfCell && ratio > 1) scale *= 1 / ratio - .1f;
            float anchor = item.SizeX / (float)(item.SizeX + item.SizeY);
            Vector2 topLeft = center - new Vector2(art.Source.Width * anchor, art.Source.Height * .4f) * scale;
            art.Draw(g, content, new((int)MathF.Round(topLeft.X), (int)MathF.Round(topLeft.Y),
                (int)MathF.Round(art.Source.Width * scale), (int)MathF.Round(art.Source.Height * scale)));
            if (actor == null)
            {
                // 0xF5802 attaches NPC 94 to the base at (70% width, 0) with a bottom-left anchor.
                storePrincess ??= content.Actor("princess");
                Vector2 origin = topLeft + new Vector2((int)(art.Source.Width * .7f), art.Source.Height) * scale;
                storePrincess.DrawFromModuleBottomLeft(g, 3, elapsed, origin.X, origin.Y, scale);
            }
            else
            {
                Vector2 origin = topLeft + new Vector2(actor.X, actor.Y) * scale;
                Sheet(actor.Sheet).Draw(g, actor.Action, elapsed, origin.X, origin.Y, scale);
            }
            return true;
        }

        var sheet = Sheet(item.Id == 14512 && night ? "night_owl" : actor.Sheet);
        int action = item.Id == 14512 && night ? 0 : actor.Action;
        float actorScale = layout.Scale * layout.AnimationScale;
        if (actor.Sheet == "wildlife")
        {
            // A normal Cocos sprite uses the centre of the current frame (the squirrel).
            var size = sheet.FrameSize(action, elapsed);
            center -= new Vector2(size.Width, size.Height) * (.5f * actorScale);
        }
        else
        {
            // The original parent has no content size. 0xF8ACC reads the first module before
            // setting its local offset, so catalogue trims never enter this calculation.
            int height = sheet.FirstModuleHeight(action);
            center += (layout.AnimationPosition + new Vector2(0, height * 2 / 3)) * actorScale;
        }
        sheet.Draw(g, action, elapsed, center.X, center.Y, actorScale);
        return true;
    }

    private void LoadStoreMotion()
    {
        using var doc = JsonDocument.Parse(content.Data("Scenery_store_motion"));
        storeLayouts = [];
        foreach (var entry in doc.RootElement.GetProperty("layouts").EnumerateObject())
        {
            var a = entry.Value;
            storeLayouts.Add(int.Parse(entry.Name, CultureInfo.InvariantCulture), new(new(a[0].GetSingle(), a[1].GetSingle()),
                a[2].GetSingle(), new(a[3].GetSingle(), a[4].GetSingle()), a[5].GetSingle()));
        }
        foreach (var entry in doc.RootElement.GetProperty("animations").EnumerateObject())
        {
            int id = int.Parse(entry.Name, CultureInfo.InvariantCulture);
            var actor = new Binding(entry.Value.GetProperty("sheet").GetString()!,
                entry.Value.GetProperty("action").GetInt32(), false, 0, 0);
            storeAnimations.Add(id, actor);
            if (!entry.Value.TryGetProperty("mapOrigin", out var origin)) continue;
            // Reuse the touch sheet when available. Keep the first module of the
            // original pose for production flags, independent of the display action.
            interactions.TryAdd(id, actor with { X = origin[0].GetSingle(), Y = origin[1].GetSingle() });
            displayActions.Add(id, interactions[id]);
        }
    }

    internal int? FirstPlacedModuleHeight(int id) => placed.TryGetValue(id, out var binding) && !binding.Overlay
        ? Sheet(binding.Sheet).FirstModuleHeight(binding.Action) : null;

    // A Building backed by an ASprite has its authored origin at the world foot.
    // The hiring clock is attached at the first module's height on a zero-size parent.
    internal bool TryDrawBuildingActor(DrawingContext g, int id, Vector2 foot, bool flipped, double elapsed, out int clockHeight)
    {
        clockHeight = 0;
        if (!placed.TryGetValue(id, out var binding) || binding.Overlay) return false;
        var sheet = Sheet(binding.Sheet);
        sheet.Draw(g, binding.Action, elapsed, foot.X, foot.Y, flipX: flipped);
        clockHeight = sheet.FirstModuleHeight(binding.Action);
        return true;
    }

    private void DrawMotion(DrawingContext graphics, Binding binding,float x,float y,float scale,bool flip,double time,ManorNight? owlClock)
    {
        if (owlClock is {Active:true}) Sheet("night_owl").Draw(graphics,0,owlClock.Elapsed,x,y,scale,flip);
        else Sheet(binding.Sheet).Draw(graphics,binding.Action,owlClock?.OwlDayElapsed ?? time,x,y,scale,flip);
    }

    internal void DrawWater(DrawingContext graphics, Vector2 camera, Rect view, double time)
    {
        foreach (var actor in water)
        {
            float x = actor.X - camera.X, y = actor.Y - camera.Y;
            if (x < view.X - 220 || x > view.X + view.Width + 220 ||
                y < view.Y - 220 || y > view.Y + view.Height + 220) continue;
            Sheet(actor.Sheet).Draw(graphics, actor.Action, time, x, y, flipX: actor.Flip);
        }
    }
}

