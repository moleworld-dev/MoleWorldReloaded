using WindEngine.Graphics.Drawing;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private sealed class IslandPet(PlacedDecor placement, IslandMapWalker walker)
    {
        internal readonly IslandMapWalker Walker = walker;
        internal bool Flipped = placement.Flipped;
        internal double GreetStart, GreetEnd;
    }

    private readonly Dictionary<IslandEditTarget, IslandPet> islandPets = [];
    internal Vector2? IslandPetPosition(IslandEditTarget target) => islandPets.TryGetValue(target, out var pet) ? pet.Walker.Position : null;

    private void UpdateIslandPets(double seconds)
    {
        foreach (var target in islandPets.Keys)
            if (!game.State.Decor.Any(item => item.Id == target.Id && item.Site == target.Site))
                islandPets.Remove(target);
        foreach (var item in game.State.Decor)
        {
            if (item.ConstructionReady != 0 || !game.Decor(item.Id).Roaming) continue;
            var target = new IslandEditTarget(item.Id, item.Site);
            if (!islandPets.TryGetValue(target, out var pet) || pet.Flipped != item.Flipped)
            {
                var start = game.NearestResidentTile(item.Site.Center);
                var walker = new IslandMapWalker(start, unchecked((item.Id * 7919) ^ (start.X * 31 + start.Y)));
                islandPets[target] = pet = new(item, walker);
            }
            if (animation < pet.GreetEnd) continue;
            pet.Walker.Wander(game, seconds, item.Id == 14508 ? 44.7f / 4 : 44.7f);
        }
    }

    private bool PetGreet(IslandPet pet) => animation < pet.GreetEnd;
    private double PetTime(IslandPet pet) => PetGreet(pet) ? animation - pet.GreetStart : animation;

    private void DrawIslandPet(DrawingContext g, IslandEditTarget target, IslandPet pet)
    {
        var pos = pet.Walker.Position - camera;
        bool greeting = PetGreet(pet);
        bool flip = greeting && target.Id != 14508 || (pet.Walker.FacingLeft ^ (target.Id is >= 16012 and <= 16016));
        content.PetArt.DrawWorld(g, target.Id, pos.X, pos.Y, flip, greeting, PetTime(pet));
    }

    private bool IslandPetHit(IslandEditTarget target, IslandPet pet, Vector2 world)
    {
        var size = content.PetArt.FrameSize(target.Id, PetGreet(pet), PetTime(pet));
        var d = world - pet.Walker.Position;
        return Math.Abs(d.X) <= size.Width * .5f && d.Y >= -size.Height * 1.5f && d.Y <= size.Height * .5f;
    }

    private Rect IslandPetFlag(IslandEditTarget target, IslandPet pet)
    {
        var ico = content.Picture("HudExperience");
        int offset = target.Id switch { 14137 or 14157 or 14519 or 14521 => -15, 14508 => -40, _ => 15 };
        var pos = pet.Walker.Position - camera;
        double bob = 3 * (1 - Math.Abs(animation % .8 / .4 - 1));
        return new((int)MathF.Round(pos.X - ico.Width * .5f), (int)Math.Round(pos.Y - (60 + offset) - ico.Height / 2f - bob),
            ico.Width, ico.Height);
    }

    private bool TouchIslandPet(IslandEditTarget target, IslandPet pet, long now)
    {
        var image = DecorImage(target.Id, target.Site, pet.Flipped);
        if (CollectDecorProduction(image, now) || PetGreet(pet)) return true;
        pet.GreetStart = animation;
        pet.GreetEnd = animation + content.PetArt.GreetingDuration(target.Id);
        playUi(target.Id switch { 14508 => 114, 14519 => 122, 14521 => 123, >= 16012 and <= 16016 => 201, _ => 93 });
        return true;
    }
}
