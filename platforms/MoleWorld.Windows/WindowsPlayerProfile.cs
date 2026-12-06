using System;
using System.IO;

namespace MoleWorld.Windows;

internal static class WindowsPlayerProfile
{
    internal const string DirectoryName = "v45";

    // The older Windows player can still open its own v44 profile. Seed the new
    // player's private directory once, including the story, options and other estates.
    internal static void ImportPrevious(string gameRoot)
    {
        string source = Path.Combine(gameRoot, "v44", "userdata");
        string target = Path.Combine(gameRoot, DirectoryName);
        string userData = Path.Combine(target, "userdata");
        if (Directory.Exists(userData) || !Directory.Exists(source)) return;

        string staging = Path.Combine(target, "import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = false,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (string file in Directory.EnumerateFiles(source, "*", options))
            {
                string copy = Path.Combine(staging, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            Directory.Move(staging, userData);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }
}
