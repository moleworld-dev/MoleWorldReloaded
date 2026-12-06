using MoleWorld.Client;
using WindEngine.Platforms.Web;

BrowserApplication.Run("moleworld.manor", services => new ManorApp(services),
    new BrowserHostOptions { LogicalWidth = 1024, LogicalHeight = 768 });
