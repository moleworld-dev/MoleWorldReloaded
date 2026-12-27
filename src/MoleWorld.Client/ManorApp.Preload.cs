using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using WindEngine.Resources;
using WindEngine.Resources.Loading;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private enum Prepare { None, Home, Shop, Shells, Events, Friends, Island, Fruit, Bugs, Mining, Plow, Fishing, WashRoom }
    private readonly List<ResourceGroupPreload> preparedImages = [];
    private Prepare preparation;
    private bool waitingForPageDraw;

    private Prepare NextImages()
    {
        if (farmAudioSuspended || Resources.MemoryPressure != GraphicsMemoryPressure.Normal) return Prepare.None;
        if (page == Page.Title) return Prepare.Home;
        if (page == Page.Travel && travelScreen != TravelScreen.Saves && Game.Level >= 18) return Prepare.Island;
        if (page == Page.Vip && vipDetails) return Prepare.Shells;
        if (manorHudPress && (mouseDown || finger.HasValue))
        {
            if (VillageHudInteractive)
            {
                return hud.VillageCommandAt(pressPoint) switch
                {
                    ManorCommand.Events => Prepare.Events,
                    ManorCommand.Friends => Prepare.Friends,
                    ManorCommand.FreeShells => Prepare.Shells,
                    ManorCommand.Build => Prepare.Shop,
                    _ => Prepare.None
                };
            }

            if (page == Page.Island && island!.ShowingMap)
            {
                if (ManorHud.Inside(island.FreeShellSign, pressPoint)) return Prepare.Shells;
                if (ManorHud.Inside(island.BuildSign, pressPoint)) return Prepare.Shop;
            }
        }

        int game = page switch
        {
            Page.ArcadeRoom when arcadeSite is {} site => Game.ArcadeRoomGame(site),
            Page.Games => menuGame == 0 ? 5 : menuGame,
            _ => 0
        };
        return game switch
        {
            1 => Prepare.Fruit, 2 => Prepare.Bugs, 3 => Prepare.Mining, 4 => Prepare.Plow,
            5 when page != Page.Games || menuGame == 0 => Prepare.Fishing, 6 => Prepare.WashRoom,
            _ => Prepare.None
        };
    }

    private void PreparePageImages()
    {
        var next = NextImages();
        if (next != preparation)
        {
            // Keep the preload lease through the first draw. The destination takes its own
            // handle on first use, even if several simulation steps run before that draw.
            if (next == Prepare.None && preparedImages.Count > 0 && !farmAudioSuspended &&
                Resources.MemoryPressure == GraphicsMemoryPressure.Normal)
            {
                waitingForPageDraw = true;
                return;
            }
            CancelPagePreparation();
            preparation = next;
            switch (next)
            {
                case Prepare.Home:
                    Queue("Actor_mole", ResourceLoadPriority.Normal);
                    Queue("HudUserBoard");
                    Queue("HudBuild");
                    break;
                case Prepare.Shop:
                case Prepare.Shells:
                    Queue("StoreAtlas", ResourceLoadPriority.High);
                    Queue("IpadStoreBack");
                    Queue(next == Prepare.Shop ? "StoreLockMask" : "StoreShellAtlas");
                    break;
                case Prepare.Events:
                    Queue("ActivityForecast", ResourceLoadPriority.High);
                    Queue("QuestClose");
                    Queue("QuestPageArrow");
                    break;
                case Prepare.Friends:
                    Queue("FriendsGround0", ResourceLoadPriority.Normal);
                    Queue("FriendsSearch");
                    break;
                case Prepare.Island:
                    Queue("Actor_island_mole");
                    Queue("ResortCoast");
                    Queue("ResortStores");
                    break;
                case Prepare.None: break;
                default:
                    Queue(next switch
                    {
                        Prepare.Fruit => "CutFruit_sheet", Prepare.Bugs => "Bugs_sheet",
                        Prepare.Mining => "Mining_sheet", Prepare.Plow => "Plow_sheet",
                        Prepare.WashRoom => "Washroom_sheet", _ => "Fishing_fishing"
                    });
                    Queue("TimedArcadeAtlas");
                    break;
            }
        }
        waitingForPageDraw = false;
        foreach (var item in preparedImages)
            if (item.LoadedCount != item.TotalCount) item.Advance(TimeSpan.Zero);

        void Queue(string id, ResourceLoadPriority priority = ResourceLoadPriority.Background)
        {
            var image = Resources.Get<Image>(new("mole", id));
            if (!image.CaptureResidency().IsLoaded)
                preparedImages.Add(image.BeginPreload(priority));
        }
    }

    private void CancelPagePreparation()
    {
        foreach (var item in preparedImages) item.Dispose();
        preparedImages.Clear();
        preparation = Prepare.None;
        waitingForPageDraw = false;
    }
}
