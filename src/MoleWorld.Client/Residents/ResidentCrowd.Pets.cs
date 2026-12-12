using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private sealed class PetWalker(ManorPet pet) : Walker(pet.Site, 0)
    {
        internal readonly int Id = pet.Id, Key = pet.Key;
        internal int Reward;
        internal double HelloUntil, RewardUntil;
    }

    private readonly Dictionary<int, PetWalker> pets = [];
    private ManorPetArt? petArt;
    internal Vector2? PetPosition(int key) => pets.TryGetValue(key, out var pet) ? pet.Position : null;

    private void AddPets(ManorScene scene, FarmGame game, double dt, DateTimeOffset now, ManorContent content)
    {
        if (pets.Count != game.ActivePets.Count || pets.Count > 0 && !pets.ContainsKey(game.ActivePets[^1].Key))
            foreach (var key in pets.Keys.ToArray())
                if (!game.ActivePets.Any(p => p.Key == key)) pets.Remove(key);
        foreach (var item in game.ActivePets)
        {
            petArt ??= content.PetArt;
            xpIcon ??= content.Picture("HudExperience");
            if (!pets.TryGetValue(item.Key, out var pet)) pets[item.Key] = pet = new(item);
            SetNpcPrompt(pet, game.PetGiftReady(pet.Key, now) ? xpIcon : null);
            if (clock >= pet.HelloUntil) WalkPet(scene, game, pet, dt);
            pet.Position = Vector2.Lerp(scene.Center(pet.From), scene.Center(pet.To), (float)pet.Progress);
            ordered.Add(pet);
        }
    }

    private void WalkPet(ManorScene scene, FarmGame game, PetWalker pet, double dt)
    {
        double speed = pet.Id == 14508 ? 44.7 / 4 : 44.7;
        WalkToMapEdge(scene, game, pet, dt, speed, mirrorFacing: pet.Id is >= 16012 and <= 16016);
    }

    private Rect PetBadge(PetWalker pet, Vector2 at)
    {
        // AnimalAnimation attaches the animated modules in a batch below this empty parent.
        int nativeOffset = pet.Id switch { 14137 or 14157 or 14519 or 14521 => -15, 14508 => -40, 14522 or 14523 => -5, _ => 15 };
        var center = NpcPrompt.Center(at - new Vector2(0, 60 + nativeOffset), xpIcon!, clock - (pet.Prompt?.Started ?? 0));
        return NpcPrompt.Bounds(center, xpIcon!);
    }

    private double PetFrameTime(PetWalker pet, bool greeting) => greeting
        ? petArt!.GreetingDuration(pet.Id) - (pet.HelloUntil - clock) : pet.Clock;

    private void DrawPet(DrawingContext g, PetWalker pet, Vector2 at)
    {
        bool greeting = clock < pet.HelloUntil;
        double time = PetFrameTime(pet, greeting);
        petArt!.DrawWorld(g, pet.Id, at.X, at.Y, greeting && pet.Id != 14508 || pet.Flip, greeting, time);
        if (pet.Prompt != null)
        {
            var r = PetBadge(pet, at);
            g.DrawImage(xpIcon!, r.X, r.Y, r.Width, r.Height);
        }
    }

    internal void DrawPetRewards(DrawingContext g, ManorHud hud, Vector2 camera)
    {
        foreach (var pet in pets.Values)
        {
            if (clock >= pet.RewardUntil) continue;
            var r = PetBadge(pet, pet.Position - camera);
            int rise = (int)((1 - (pet.RewardUntil - clock)) * 25);
            g.DrawImage(xpIcon!, r.X, r.Y - rise, r.Width, r.Height);
            hud.Text(g, $"+{pet.Reward}", r.X + r.Width, r.Y - rise, 19, ManorHud.Cream);
        }
    }

    internal bool TouchPet(Vector2 world, FarmGame game, DateTimeOffset now, Action<int> play, Action save)
    {
        for (int i = ordered.Count - 1; i >= 0; --i)
        {
            if (ordered[i] is not PetWalker pet) continue;
            bool greeting = clock < pet.HelloUntil;
            var size = petArt!.FrameSize(pet.Id, greeting, PetFrameTime(pet, greeting));
            var d = world - pet.Position;
            bool onBody = Math.Abs(d.X) <= size.Width * .5f && d.Y >= -size.Height * 1.5f && d.Y <= size.Height * .5f;
            if (!onBody) continue;
            if (greeting) return true;
            if (game.ClaimPetGift(pet.Key, now) is > 0 and var reward)
            {
                // The model emits FarmAction.Collect, which already plays native sound 99.
                SetNpcPrompt(pet, null);
                pet.Reward = reward;
                pet.RewardUntil = clock + 1;
                save();
            }
            else
            {
                pet.HelloUntil = clock + petArt.GreetingDuration(pet.Id);
                play(pet.Id switch {14508 => 114, 14519 => 122, 14521 => 123, 14522 => 140, 14523 => 139,
                    >= 14295 and <= 14301 => 161, >= 16012 and <= 16016 => 201, _ => 93});
            }
            return true;
        }
        return false;
    }
}
