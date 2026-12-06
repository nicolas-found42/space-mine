using System.Runtime.InteropServices;

namespace FarClaim.Desktop;

internal static class ProbeWindow
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Opacity(IntPtr window, float opacity);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Visibility(IntPtr window);

    public static void Hide(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        var (platform, name) = OperatingSystem.IsMacOS() ? ("osx", "libSDL2-2.0.0.dylib") :
            OperatingSystem.IsWindows() ? ($"win-{Architecture()}", "SDL2.dll") : ($"linux-{Architecture()}", "libSDL2-2.0.so.0");
        var path = Path.Combine(AppContext.BaseDirectory, "runtimes", platform, "native", name);
        if (!NativeLibrary.TryLoad(path, out var library)) return;
        try
        {
            if (NativeLibrary.TryGetExport(library, "SDL_SetWindowOpacity", out var opacity))
                Marshal.GetDelegateForFunctionPointer<Opacity>(opacity)(window, 0);
            if (NativeLibrary.TryGetExport(library, "SDL_HideWindow", out var hide))
                Marshal.GetDelegateForFunctionPointer<Visibility>(hide)(window);
        }
        finally { NativeLibrary.Free(library); }
    }

    private static string Architecture() => RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64
        ? "arm64" : "x64";
}
