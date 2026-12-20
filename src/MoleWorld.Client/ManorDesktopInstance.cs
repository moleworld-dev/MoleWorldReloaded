using WindEngine.App.Services;
using MoleWorld.Platforms.Windows;
using WindEngine;

namespace MoleWorld.Client;

/// <summary>Route a Windows notification launch to the player that owns this save directory.</summary>
public sealed class ManorDesktopInstance : IDisposable
{
    private readonly string directory;
    private readonly WindowsManorInstance? windows;
    private readonly FileStream? legacyLock;
    private readonly bool legacyInUse;
    private ManorDesktopInstance(string directory, string? uri)
    {
        this.directory = directory;
        if (OperatingSystem.IsWindowsVersionAtLeast(6))
            windows = WindowsManorInstance.Open(directory, uri);
        else if (OperatingSystem.IsWindows())
        {
            // XP balloons target the running window. Keep a single writer without the Vista pipe identity APIs.
            var profile = Directory.CreateDirectory(directory);
            try
            {
                legacyLock = new FileStream(Path.Combine(profile.FullName, ".manor-instance.lock"), FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException error) when ((error.HResult & 0xffff) is 32 or 33) { legacyInUse = true; }
        }
    }

    public bool IsPrimary => windows?.IsPrimary ?? !legacyInUse;
    public bool Forwarded => windows?.Forwarded ?? false;
    public static ManorDesktopInstance Open(string directory, string? uri) => new(directory, uri);

    public delegate bool TryDecodeActivation(string directory, string uri, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? payload);

    public void Attach(nint window, SystemNotifications notifications, TryDecodeActivation decode)
    {
        if (windows == null) return;
        windows.AttachWindow(window, uri =>
        {
            if (decode(directory, uri, out var payload))
                notifications.ReceiveActivation(payload);
        });
    }

    public void Dispose()
    {
        windows?.Dispose();
        legacyLock?.Dispose();
    }
}
