using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const int OpenAirCinemaId = FarmGame.OpenAirCinemaId;
    private FarmGame? cinemaEstate;
    private int cinemaFilm = 3;
    private double cinemaFlashStarted = double.NegativeInfinity;

    private void DrawOpenAirCinema(DrawingContext g, Rect body, bool flipped)
    {
        bool sameEstate = cinemaEstate == Game;
        int frame = sameEstate ? cinemaFilm : 3;
        var strip = content.Picture("CinemaReels");
        void Layer(int number, int width, int height, int x, int y)
        {
            var region = new Rect((number - 1) * 108, 0, width, height);
            var dest = new Rect(body.X + x - width / 2, body.Y + body.Height - y - height / 2, width, height);
            g.DrawImageMirror(strip, dest, region, flipped);
        }

        Layer(frame, 108, 116, flipped ? 140 : 220, 166);
        int lampX = flipped ? 226 : 134;
        Layer(2, 98, 97, lampX, 125);
        double flash = (animationTime - cinemaFlashStarted) * 24;
        if (sameEstate && flash is >= 0 and < 4)
            Layer(1 + ((int)flash & 1), 98, 97, lampX, 125);
    }

    // The upright screen extends above the ground tiles. Its scene image is a sloping parallelogram.
    private Tile? PickCinemaScreen(Vector2 p)
    {
        foreach (var bed in VisibleSites().Reverse())
        {
            if (Game.GetStructureId(bed.Tile) != OpenAirCinemaId || Game.GetLand(bed.Tile) != LandStage.Ready) continue;
            var item = ManorCatalog.Default.FindItem(OpenAirCinemaId)!;
            var art = content.Catalog.World(OpenAirCinemaId)!.Value;
            bool flipped = Game.IsFlipped(bed.Tile);
            float anchor = BuildingAnchor(item);
            var foot = bed.Foot - camera;
            float left = foot.X - art.Source.Width * (flipped ? 1 - anchor : anchor);
            float x = p.X - left - (flipped ? 140 : 220) + 54;
            float y = p.Y - (foot.Y - 166 - 58);
            float slope = (flipped ? 108 - x : x) * .5f;
            if (x is >= 0 and < 108 && y >= slope && y < slope + 63) return bed.Tile;
        }
        return null;
    }

    private bool TryUseOpenAirCinema(Tile site)
    {
        if (Game.GetStructureId(site) != OpenAirCinemaId || Game.GetLand(site) != LandStage.Ready) return false;
        if (cinemaEstate != Game) cinemaFilm = 3;
        cinemaEstate = Game;
        cinemaFilm = cinemaFilm == 7 ? 3 : cinemaFilm + 1;
        cinemaFlashStarted = animationTime;
        selected = site;
        PlayFarmSound(OpenAirCinemaId);
        if (Game.IsProductionReady(site, CurrentTime)) CollectFacilityOutput(site);
        return true;
    }
}
