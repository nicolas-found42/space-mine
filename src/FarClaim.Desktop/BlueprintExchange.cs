using System.Runtime.InteropServices;
using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private string BlueprintFolder => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(saveFile))!, "Blueprints");
    private string[] blueprintFiles = [];
    private int filePage;

    private void ExportFile(FitDoctrine design)
    {
        try
        {
            Directory.CreateDirectory(BlueprintFolder);
            var stem = new string(design.Name.Where(char.IsAsciiLetterOrDigit).Take(24).ToArray());
            var name = $"{stem}-{Guid.NewGuid().ToString("N")[..8]}.ship.json";
            using (var file = new FileStream(Path.Combine(BlueprintFolder, name), FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(file)) writer.Write(Blueprint.From(design).Export());
            Toast($"Exported beside save · Blueprints/{name}", true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Toast("Cannot write to the Blueprints folder beside this save.", false);
        }
    }

    private void OpenExchangeFiles()
    {
        filePage = 0;
        sharing = true;
        communityListings = false;
        try
        {
            blueprintFiles = Directory.Exists(BlueprintFolder) ? Directory.GetFiles(BlueprintFolder, "*.ship.json")
                .OrderByDescending(File.GetLastWriteTimeUtc).ToArray() : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            blueprintFiles = [];
            Toast("Cannot read the Blueprints folder beside this save.", false);
        }
    }

    private void ImportPlan(string? path)
    {
        try
        {
            string text;
            if (path == null) text = Clipboard.Read();
            else
            {
                using var file = File.OpenRead(path);
                if (file.Length > Blueprint.Limit) throw new InvalidDataException("Blueprint file is too large.");
                var bytes = new byte[file.Length];
                file.ReadExactly(bytes);
                text = System.Text.Encoding.UTF8.GetString(bytes);
            }
            var plan = Blueprint.Import(text);
            if (!Apply(new SaveFitDoctrine(plan.Name, plan.Hull, plan.Fit, plan.Tag, plan.Parts)).Ok) return;
            ResetLibrary();
            if (plan.Parts == default) ChangeDraft(plan.Hull, plan.Fit);
            else
            {
                editing = campaign.State.FitDoctrines![^1].Id;
                selection = plan.Parts;
            }
        }
        catch (InvalidDataException e) { Toast(e.Message, false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException)
        {
            Toast("Cannot read that blueprint. Check the file or clipboard.", false);
        }
    }

    private void CopyPlan(FitDoctrine design)
    {
        try
        {
            Clipboard.Write(Blueprint.From(design).Export());
            Toast("Copied blueprint text. Paste in Library / Import.", true);
        }
        catch (Exception e) when (e is IOException or DllNotFoundException or EntryPointNotFoundException)
        {
            Toast("Clipboard unavailable. Use Export File.", false);
        }
    }

    private void DrawExchangeFiles()
    {
        if (communityListings) { DrawCommunityListings(); return; }
        Label("IMPORT A DESIGN   /   ADDS A COPY TO THIS LIBRARY WITHOUT INSTALLING IT", 62, 364, Ink.Amber);
        Button(new(733, 390, 232, 37), "BLUEPRINT EXCHANGE", OpenCommunityListings);
        Label("Place .ship.json files in Blueprints beside this campaign save.", 62, 402);
        if (blueprintFiles.Length == 0) Label("No files here yet. Paste blueprint text or refresh after copying a file.", 62, 490);
        for (var i = 0; i < 5 && filePage * 5 + i < blueprintFiles.Length; i++)
        {
            var path = blueprintFiles[filePage * 5 + i];
            Button(new(62, 440 + 42 * i, 900, 36), $"IMPORT   /   {Path.GetFileName(path)}", () => ImportPlan(path));
        }
        Button(new(62, 661, 137, 39), "NEWER", () => filePage--, filePage > 0, disabledReason: "ALREADY AT THE NEWEST FILES");
        Button(new(209, 661, 137, 39), "OLDER", () => filePage++, (filePage + 1) * 5 < blueprintFiles.Length,
            disabledReason: "NO OLDER FILES");
        Button(new(356, 661, 159, 39), "REFRESH", OpenExchangeFiles);
        Button(new(525, 661, 260, 39), "PASTE TEXT", () => ImportPlan(null));
        Button(new(795, 661, 170, 39), "BACK", () => sharing = false);
    }

    // Use the same SDL2 library shipped with DesktopGL on each platform.
    private static class Clipboard
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int SetText([MarshalAs(UnmanagedType.LPUTF8Str)] string text);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr GetText();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void Release(IntPtr buffer);

        private static readonly Lazy<IntPtr> Library = new(() => NativeLibrary.Load(
            OperatingSystem.IsWindows() ? "SDL2.dll" : OperatingSystem.IsMacOS() ? "libSDL2-2.0.0.dylib" : "libSDL2-2.0.so.0",
            typeof(FarClaimGame).Assembly, null));
        private static T Bind<T>(string symbol) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(Library.Value, symbol));

        public static void Write(string text)
        {
            if (Bind<SetText>("SDL_SetClipboardText")(text) != 0) throw new IOException();
        }

        public static string Read()
        {
            var release = Bind<Release>("SDL_free");
            var data = Bind<GetText>("SDL_GetClipboardText")();
            if (data == IntPtr.Zero) throw new IOException();
            try { return Marshal.PtrToStringUTF8(data) ?? ""; }
            finally { release(data); }
        }
    }
}
