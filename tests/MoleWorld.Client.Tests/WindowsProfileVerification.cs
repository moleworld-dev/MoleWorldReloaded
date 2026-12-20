using WindEngine.Input;
using WindEngine.Graphics.Rendering;
using MoleWorld.Client;
using MoleWorld.Simulation;
using MoleWorld.Windows;
using WindEngine;
using WindEngine.Platforms.Windows;

internal static class WindowsProfileVerification
{
    internal static void Run(string source, string mapFile, string screenshots)
    {
        string root = Directory.CreateTempSubdirectory("mole-profile-import-").FullName;
        string previous = Path.Combine(root, "v44", "userdata");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(previous, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        WindowsPlayerProfile.ImportPrevious(root);
        string current = Path.Combine(root, WindowsPlayerProfile.DirectoryName, "userdata");
        foreach (string file in Directory.EnumerateFiles(previous, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(current, Path.GetRelativePath(previous, file));
            if (!File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(copy)))
                throw new InvalidDataException("The imported profile differs at " + copy);
        }
        string home = Path.Combine(current, "manor", "home.bin");
        var map = ManorScene.Load(File.ReadAllBytes(mapFile)).Map;
        var now = DateTimeOffset.Now;
        if (!FarmGame.TryLoad(map, File.ReadAllBytes(home), now, out var game))
            throw new InvalidDataException("The imported manor could not be opened.");
        byte[] saved = game.Save();
        File.WriteAllBytes(home, saved);
        WindowsPlayerProfile.ImportPrevious(root);
        if (!File.ReadAllBytes(home).SequenceEqual(saved) ||
            !FarmGame.TryLoad(map, saved, now, out var reopened) || reopened.Level != game.Level ||
            reopened.ActiveQuestId != game.ActiveQuestId || reopened.Coins != game.Coins)
            throw new InvalidDataException("Reopening replaced the current manor or changed its progress.");
        Directory.CreateDirectory(screenshots);
        string profileRoot = Path.GetDirectoryName(current)!;
        using var host = new WindowsHost(new WindowOptions("摩尔庄园 · 已有庄园", profileRoot)
        {
            Width = 1024,
            Height = 768,
            Backend = GraphicsBackend.Direct3D11
        });
        ManorVerification? player = null;
        host.Run(services => player = new(services, profileRoot, screenshots, false) { ImportedProgress = (game.Level, game.ActiveQuestId) });
        if (player?.Completed != true) throw new InvalidOperationException("The imported manor window closed before entering the estate.");
        Console.WriteLine($"Windows D3D11 imported and reopened level {game.Level}, quest {game.ActiveQuestId}. Isolated profile: {current}");
    }
}

internal sealed partial class ManorVerification
{
    internal (int Level, int Quest)? ImportedProgress { get; init; }

    private IEnumerable<bool> VerifyImportedWindow(int level, int quest)
    {
        EnterWithPrimaryTouch();
        if (InCampaign || InMainQuestDialog) Key(KeyCode.Escape);
        yield return true;
        if (InMainQuestDialog) { Key(KeyCode.Escape); yield return true; }
        Require(InManor && Game.Level == level && Game.ActiveQuestId == quest, "The Windows window loaded the imported player's level and main quest.");
        Capture("imported-manor");
    }
}
