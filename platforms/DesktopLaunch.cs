namespace MoleWorld.Platforms;

internal sealed record DesktopLaunch(int Frames, string? DataRoot, string? NotificationUri)
{
    internal static DesktopLaunch? Parse(string[] args)
    {
        int frames = 0;
        string? dataRoot = null, notificationUri = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--frames" when i + 1 < args.Length && int.TryParse(args[++i], out frames) && frames > 0:
                    break;
                case "--data-root" when i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]):
                    dataRoot = Path.GetFullPath(args[++i]);
                    break;
                case "--wind-notification" when notificationUri == null && i + 1 < args.Length:
                    notificationUri = args[++i];
                    break;
                default:
                    Console.Error.WriteLine("MoleWorld [--frames N] [--data-root directory]");
                    return null;
            }
        }
        return new(frames, dataRoot, notificationUri);
    }
}
