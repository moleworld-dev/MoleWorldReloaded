using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Social;

internal sealed partial class ManorVisitsView
{
    private sealed record GuestAnimal(CareAnimal Animal, Vector2 FlagBase, Vector2 ExperienceBase);
    private sealed class AnimalCareFlag(GuestAnimal target)
    {
        internal GuestAnimal Target { get; } = target;
        internal int Experience;
        internal bool Herb;
        internal double Elapsed;
        internal Vector2 SoapBase;
    }

    private const double SoapSeconds = 25d / 24;
    private readonly List<AnimalCareFlag> animalFlags = [];
    private AnimalCareFlag? pressedAnimal;
    internal bool WashingAnimal => animalFlags.Any(f => f.Experience > 0 && f.Elapsed < SoapSeconds);
    internal IReadOnlyList<(int Instance, int ObjectId, Vector2 World)> AnimalCareTargets => animalFlags
        .Where(f => f.Experience == 0)
        .Select(f => (f.Target.Animal.InstanceId, f.Target.Animal.ObjectId, f.Target.FlagBase)).ToArray();

    internal IReadOnlyList<(int Instance, int ObjectId, Vector2 Point)> AnimalCareFlags =>
        animalFlags.Where(f => f.Experience == 0).Select(f => (f.Target.Animal, Bounds: AnimalFlagBounds(f)))
        .Where(row => OnGuestScreen(row.Bounds)).Select(row => (row.Animal.InstanceId, row.Animal.ObjectId,
            new Vector2(row.Bounds.X + row.Bounds.Width / 2, row.Bounds.Y + row.Bounds.Height / 2))).ToArray();

    private static GuestAnimal[] ReadGuestAnimals(JsonElement map, int tileHeight)
    {
        List<GuestAnimal> targets = [];
        foreach (var sprite in map.GetProperty("sprites").EnumerateArray())
        {
            int id = sprite.GetProperty("objectId").GetInt32();
            // findAnimalTypeByObjectId: is the Object branch. Dogs belong to the separate Actor list.
            if (id is not (>= 10001 and <= 10006 or 14126 or 14159 or 14164) ||
                sprite.GetProperty("layer").GetString() != "object") continue;
            int instance = sprite.GetProperty("index").GetInt32();
            float x = sprite.GetProperty("left").GetInt32() + sprite.GetProperty("w").GetInt32() * sprite.GetProperty("anchorX").GetSingle();
            float y = sprite.GetProperty("top").GetInt32() + sprite.GetProperty("h").GetInt32() * sprite.GetProperty("anchorY").GetSingle();
            int height = sprite.GetProperty("heightTiles").GetInt32() * tileHeight;
            targets.Add(new(new(instance, id), new(x, y - height), new(x - 18, y - height * .5f)));
        }
        return targets.ToArray();
    }

    private void BeginGuestAnimalCare(FarmGame game, DateTimeOffset now)
    {
        animalFlags.Clear();
        if (!visitingNeighborFriend || estate == null) return;
        var animals = estate.Animals;
        foreach (var animal in game.BeginFriendAnimalCare(GuestKey, animals.Select(a => a.Animal).ToArray(), now))
            animalFlags.Add(new(animals.First(a => a.Animal == animal)));
    }

    private void EndGuestAnimalCare(FarmGame game)
    {
        game.EndFriendAnimalCare();
        animalFlags.Clear();
        pressedAnimal = null;
    }

    private void UpdateGuestAnimalCare(float dt)
    {
        foreach (var flag in animalFlags)
            if (flag.Experience > 0) flag.Elapsed += dt;
        animalFlags.RemoveAll(f => f.Experience > 0 && f.Elapsed >= SoapSeconds + 3);
    }

    private Rect AnimalFlagBounds(AnimalCareFlag flag)
    {
        var foot = flag.Target.FlagBase - camera;
        double lift = 35 * (1 - Math.Abs(flagSeconds % 2.4 / 1.2 - 1));
        return new((int)Math.Round(foot.X) - 39, (int)Math.Round(foot.Y - lift) - 82, 79, 82);
    }

    private bool OnGuestScreen(Rect r) => r.Intersects(EstateViewport);

    private Rect SoapBounds(AnimalCareFlag flag)
    {
        var foot = flag.SoapBase - camera;
        return new((int)Math.Round(foot.X) - 40, (int)Math.Round(foot.Y) - 57, 80, 57);
    }

    private void PressGuestAnimal(Vector2 point)
    {
        pressedAnimal = null;
        if (!visitingNeighborFriend || page != Page.Estate || giftPage >= 0 || guestIsland != null || flightOffered || friendNotice != null) return;
        pressedAnimal = animalFlags.FindLast(f => f.Experience == 0 ? ManorHud.Inside(AnimalFlagBounds(f), point)
            : f.Elapsed < SoapSeconds && ManorHud.Inside(SoapBounds(f), point));
    }

    private bool ReleaseGuestAnimal(FarmGame game, DateTimeOffset now)
    {
        var flag = pressedAnimal;
        pressedAnimal = null;
        if (!visitingNeighborFriend || flag == null) return false;
        // The original targeted delegate continues swallowing touches during the bath.
        if (flag.Experience > 0) return true;
        int before = game.PendingMugwort;
        int xp = game.CareFriendAnimal(GuestKey, flag.Target.Animal.InstanceId, now);
        flag.Herb = game.PendingMugwort > before;
        if (xp <= 0) { animalFlags.Remove(flag); return true; }
        var r = AnimalFlagBounds(flag);
        flag.Experience = xp;
        flag.SoapBase = camera + new Vector2(r.X + 39, r.Y + 82);
        save();
        playSound(104);
        playSound(105);
        return true;
    }

    private void DrawGuestAnimalCare(DrawingContext g, ManorContent content)
    {
        if (!visitingNeighborFriend) return;
        foreach (var flag in animalFlags)
        {
            if (flag.Experience == 0)
            {
                var bounds = AnimalFlagBounds(flag);
                if (!OnGuestScreen(bounds)) continue;
                var icon = content.Picture("FriendSoapIcon");
                g.DrawImage(content.Picture("ProductionFlag"), bounds.X, bounds.Y);
                g.DrawImage(icon, bounds.X + (bounds.Width - icon.Width) / 2,
                    (int)Math.Round(bounds.Y + bounds.Height * .4f - icon.Height * .5f));
            }
            else if (flag.Elapsed < SoapSeconds)
            {
                int frame = (int)(flag.Elapsed * 24) % 5;
                g.DrawImage(content.Picture("FriendSoapFrames"), SoapBounds(flag),
                    new Rect(frame * 80, 0, 80, 57));
            }
            else DrawVisitExperience(g, content, flag.Target.ExperienceBase, flag.Experience, flag.Elapsed - SoapSeconds, flag.Herb);
        }
    }
}
