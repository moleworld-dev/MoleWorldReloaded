using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Particles.Cocos;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool AmbientDecorationSession { get; init; }

    private IEnumerable<bool> VerifyAmbientDecorations()
    {
        const int springId = FarmGame.VacationSpringId, grillId = 14203;
        testTime = new DateTimeOffset(2026, 1, 1, 4, 0, 0, TimeSpan.Zero);
        using var art = new ManorContent(Resources);
        using var presentation = JsonDocument.Parse(art.Data("Scenery_presentation"));
        var placed = presentation.RootElement.GetProperty("placed");
        var grillArt = art.Picture("Scenery_obj_share_02_scene");
        using var spriteData = new MemoryStream(art.Data("Scenery_obj_share_02_scene_data"));
        var grillMotion = ASpriteSheet.Load(spriteData, grillArt);
        using var steamAsset = Resources.Get<ParticleAsset>(new("mole", "SpringSteam")).Load();
        using var smokeAsset = Resources.Get<ParticleAsset>(new("mole", "BarbecueSmoke")).Load();
        var mist = art.Picture("ManorMistTexture");
        Require(mist is { Width: 99, Height: 99 } && ReferenceEquals(steamAsset.Value.Texture, mist) &&
            ReferenceEquals(smokeAsset.Value.Texture, mist) &&
            steamAsset.Value.Definition is { MaxParticles: 2, Life: 3, StartSize: 160 } &&
            smokeAsset.Value.Definition is { MaxParticles: 2, Life: 3, StartSize: 60 },
            "the spring and grill share the original fog image and keep their distinct particle sizes");
        var grills = new[] { (Id: "14203", Action: 0), (Id: "14204", Action: 1), (Id: "14223", Action: 2) };
        Require(grillArt.Width > 0 && grills.All(grill =>
        {
            var actor = placed.GetProperty(grill.Id);
            return actor.GetProperty("sheet").GetString() == "obj_share_02_scene" &&
                actor.GetProperty("action").GetInt32() == grill.Action && !actor.GetProperty("overlay").GetBoolean();
        }), "all three grills use separate actions of the same original animated sprite sheet");

        var scene = ManorScene.Load(art.Data("Manor_home"));
        var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(fixture, coins: 50000, experience: 5674250, shells: 300);
        Tile FindSite(FarmGame game, int id, Tile near, Tile? source = null) =>
            (from x in Enumerable.Range(87, 23) from y in Enumerable.Range(11, 12)
             let tile = new Tile(x, y)
             where tile != source && game.CanPreviewPlacement(source, tile, id, true, false) &&
                   (source.HasValue || game.CanPreviewPlacement(null, tile, id, false, false))
             orderby Vector2.DistanceSquared(scene.Center(tile), scene.Center(near))
             select tile).First();
        Tile Place(int id, Tile near)
        {
            Tile site = FindSite(fixture, id, near);
            Require(fixture.SelectConstruction(id) && fixture.PlaceConstruction(site, CurrentTime) &&
                fixture.GetLand(site) == LandStage.Ready, $"place the original {id} in the isolated estate");
            return site;
        }

        Tile spring = Place(springId, new(96, 14));
        Tile grill = Place(grillId, new(105, 15));
        Place(FarmGame.GoodsWarehouseId, new(91, 22));
        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        Storage!.UserData.Write("manor/home.bin", fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));

        Tap(new(512, 686)); yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor && Game.GetStructureId(spring) == springId && Game.GetStructureId(grill) == grillId,
            "enter the saved estate with the finished spring and representative grill");

        Vector2 LeftBottom(Tile site, int width, int height)
        {
            Vector2 foot = ToScreen(site) + scene.BedFoot(site) - scene.Center(site);
            return new(MathF.Round(foot.X - width * .5f), MathF.Round(foot.Y - height) + height);
        }
        double animation = 0;
        IEnumerable<bool> WarmEmitters()
        {
            for (int frame = 0; frame < 27; frame++)
            {
                animation += .125;
                base.OnUpdate(TimeSpan.FromSeconds(.125));
                yield return true;
            }
        }
        void RequireEmitter(Tile site, Vector2 expected)
        {
            var emitter = DecorationAtmosphereAt(site);
            Require(emitter is { Count: > 0 and <= 2 } && emitter.Value.Origin == expected,
                $"{Game.GetStructureId(site)} has a visible two-particle emitter at {expected}: {emitter}");
        }
        void MatchGrillSmoke(int[] screen, Vector2 actorOrigin, Vector2 smokeOrigin, bool mirrored)
        {
            const int size = 72;
            int left = (int)smokeOrigin.X - size / 2, top = (int)smokeOrigin.Y - size / 2;
            using var target = Render.GraphicsDriver.CreateRenderTarget(size, size);
            grillMotion.Draw(Render.CreateGraphics(target), 0, animation, actorOrigin.X - left, actorOrigin.Y - top,
                flipX: mirrored);
            var source = new int[size * size];
            Render.GraphicsDriver.GetImageData(target, source);
            int solid = 0, smoke = 0;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int pixel = source[y * size + x];
                if ((uint)pixel >> 24 != 255) continue;
                solid++;
                if (!IsImageColor(screen[(top + y) * Width + left + x], pixel, 3)) smoke++;
            }
            Require(smoke > 8 && solid - smoke > 30,
                $"smoke changes opaque grill pixels while leaving the original animation visible ({smoke}/{solid})");
        }
        foreach (bool mirrored in new[] { false, true })
        {
            if (mirrored)
            {
                Require(Game.FlipStructure(spring, CurrentTime) && Game.FlipStructure(grill, CurrentTime),
                    "flip both originals in place");
                yield return true;
            }

            Vector2 springBody = LeftBottom(spring, 329, 267);
            Vector2 steamOrigin = springBody + new Vector2(120, -110);
            Vector2 grillActor = LeftBottom(grill, 105, 110) + new Vector2(mirrored ? 49 : 56, 0);
            Vector2 smokeOrigin = grillActor + (mirrored ? new Vector2(-20, -70) : new Vector2(-2, -75));
            var poolArea = new Rect((int)steamOrigin.X - 26, (int)steamOrigin.Y - 26, 52, 52);
            int[] baseline = ReadFrame();
            foreach (bool frame in WarmEmitters()) yield return frame;
            RequireEmitter(spring, steamOrigin);
            RequireEmitter(grill, smokeOrigin);
            int[] active = Capture(mirrored ? "02-mirrored-spring-and-grill" : "01-spring-steam-and-grill-smoke");
            int steamPixels = Changed(baseline, active, poolArea);
            Require(steamPixels > 50, "steam is visible over the pool around its original anchor");
            int curtainFrame = SpringCurtainFrame(spring);
            int curtainX = (int)springBody.X + (mirrored ? 60 : 266) - 50;
            int curtainY = (int)springBody.Y - 170;
            MatchScreenArt(active, "Scenery_spring_curtain", curtainX, curtainY, 5,
                new(curtainFrame % 4 * 100, curtainFrame / 4 * 100, 100, 100), mirrored);
            MatchGrillSmoke(active, grillActor, smokeOrigin, mirrored);
            Console.WriteLine($"Flipped={mirrored}: steam at {steamOrigin} changed {steamPixels} pool pixels, smoke overlapped the grill at {smokeOrigin}, curtain matched its source.");
        }

        Tile moved = FindSite(Game, springId, new(88, 22), spring);
        Require(Game.MoveStructure(spring, moved, CurrentTime) && Game.StoreStructure(grill, CurrentTime) &&
            Game.StoredCount(grillId) == 1, "move the spring and store the grill through the estate layout");
        yield return true;
        Require(DecorationAtmosphereAt(spring) == null && DecorationAtmosphereAt(grill) == null &&
            DecorationAtmosphereAt(moved) is not { Count: > 0 }, "old steam and smoke are gone and the moved spring starts a fresh emitter");
        Capture("03-moved-spring-and-stored-grill");
        Console.WriteLine("Moved the pool and stored the grill: old emitters cleared.");
    }
}
