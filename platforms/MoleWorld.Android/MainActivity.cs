using WindEngine.App;
using Android.App;
using Android.Content.PM;
using MoleWorld.Client;
using WindEngine;
using WindEngine.Platforms.Android;

namespace MoleWorld.Android;

[Activity(MainLauncher = true, Exported = true,
    Theme = "@android:style/Theme.DeviceDefault.NoActionBar.Fullscreen",
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard | ConfigChanges.Navigation |
        ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize |
        ConfigChanges.ScreenLayout | ConfigChanges.Density)]
public sealed class MainActivity : EngineActivity
{
    protected override AndroidHostOptions HostOptions => new() { Width = 1024, Height = 768 };
    protected override WindEngine.App.Application CreateApp(AppHostServices services) => new ManorApp(services);
}
