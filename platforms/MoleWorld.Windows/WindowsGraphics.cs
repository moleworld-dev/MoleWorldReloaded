using WindEngine.Graphics.Rendering;
using WindEngine.Platforms.Windows;

namespace MoleWorld.Windows;

internal static class WindowsGraphics
{
    internal static WindowOptions Configure(WindowOptions window, string? preference)
    {
        string? choice = preference?.Trim().ToLowerInvariant();
        var backend = choice switch
        {
            null or "" or "auto" => GraphicsBackend.Auto,
            "d3d12" => GraphicsBackend.Direct3D12,
            "d3d11" or "d3d11-flip" => GraphicsBackend.Direct3D11,
            "d3d10" => GraphicsBackend.Direct3D10,
            "d3d9" => GraphicsBackend.Direct3D9,
            "gl" => GraphicsBackend.OpenGL,
            "vulkan" => GraphicsBackend.Vulkan,
            _ => throw new ArgumentException($"Unknown Windows graphics backend '{preference}'.")
        };
        return window with
        {
            Backend = backend,
            // The game owns its HWND. Keep the old D3D11 swap chain available for compatibility and pixel tests.
            PreferDirect3D11FlipModel = backend == GraphicsBackend.Auto || choice == "d3d11-flip"
        };
    }
}
