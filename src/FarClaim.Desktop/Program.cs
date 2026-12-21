// Program.cs is a thin entry point, so the changes are correctness and robustness only.
// SHALLOW: bare usage text with no reason; the probe directory was forwarded unchecked and relative; an exception
//   in a headless --capture/--playtest run ended in a runtime abort with a platform-specific status and skipped
//   Dispose; the exit status was forwarded untruncated, although POSIX keeps only its low 8 bits.
// NOW: (1) each rejection names its cause and numbers, then prints the unchanged usage line, still exit 2.
//   (2) The probe directory is resolved once with Path.GetFullPath, so later working-directory changes cannot
//   move the output. (3) In probe mode with no debugger attached, a fault in startup, run or shutdown is written
//   to stderr with its phase and returns FaultExitCode; the game is still disposed, and a shutdown fault after a
//   run fault is reported as well. (4) status' = 255 when not Windows, status != 0 and (status & 0xFF) == 0;
//   otherwise status is returned unchanged, so a failing probe can never be read as success.
// CONSTANTS: UsageExitCode 2 (the original value). FaultExitCode 70 (sysexits.h EX_SOFTWARE, assumed not to be
//   used by ProbeExitCode). PosixStatusMask 0xFF and PosixStatusCeiling 255 (waitpid reports 8 status bits).
// BEHAVIOR CHANGES: stderr gains one reason line before the usage line. New exit-2 rejections: empty or
//   whitespace directory, a directory operand that is itself a mode switch, an unresolvable path, and a path
//   that is an existing file. FarClaimGame receives an absolute probe directory. Probe-mode crashes exit 70 with
//   a stderr trace instead of a runtime abort, so no crash dump is produced. On non-Windows, a nonzero status
//   that is a multiple of 256 exits 255. Interactive launches and debugger sessions are otherwise unchanged; an
//   unhandled exception there still crashes as before.
// LEFT OUT (needs other files): a graceful stop on SIGINT/SIGTERM needs an exit hook on FarClaimGame; creating
//   or write-testing the directory and writing a fault marker belong to the game's capture format; --help must
//   keep exiting 2.
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text.Json;

namespace FarClaim.Desktop;

internal static class Program
{
    private const string CaptureSwitch = "--capture";
    private const string BenchmarkSwitch = "--benchmark";
    private const string PlaytestSwitch = "--playtest";
    private const string OpeningSwitch = "--opening-ui";
    private const string PromoSwitch = "--promo";
    private const string AudioSwitch = "--audio-probe";
    private const string SealProbeSwitch = "--seal-probe";
    private const string SaveSwitch = "--save-file";
    private const string Usage = "Usage: FarClaim.Desktop [--demo | --save-file path | --capture directory [--only fleet|stations|hardpoints|mining|combat|smoke] | --benchmark directory | --playtest directory | --opening-ui directory | --promo directory | --audio-probe | --seal-probe session-directory exit-code]";
    private const int UsageExitCode = 2;
    private const int FaultExitCode = 70;
    private const int PosixStatusMask = 0xFF;
    private const int PosixStatusCeiling = 255;

    [STAThread]
    private static int Main(string[] args)
    {
        var demo = args is ["--demo"];
        if (demo) args = [];
#if FAR_CLAIM_DEMO
        demo = true;
#endif
        if (args is [AudioSwitch]) return FlightAudio.Probe();
        if (args is [SealProbeSwitch, var sessionDirectory, var exitText])
            return SealProbe(sessionDirectory, exitText);
        string? group = null;
        if (args is [CaptureSwitch, _, "--only", var requested])
        {
            if (!FarClaimGame.CaptureGroups.ContainsKey(requested))
                return RejectUsage($"Unknown capture group '{requested}'.");
            group = requested;
            args = args[..2];
        }
        if (args.Length != 0 && args.Length != 2)
            return RejectUsage($"Expected a switch and its path, or no arguments. Got {args.Length} arguments.");
        var mode = args.Length == 2 ? args[0] : "";
        var probeMode = mode switch
        {
            CaptureSwitch => ProbeMode.Capture,
            BenchmarkSwitch => ProbeMode.Benchmark,
            PlaytestSwitch => ProbeMode.Campaign,
            OpeningSwitch => ProbeMode.Opening,
            PromoSwitch => ProbeMode.Promo,
            _ => ProbeMode.None
        };
        var probe = probeMode != ProbeMode.None;
        if (demo && mode == SaveSwitch) return RejectUsage("Demo campaigns use their own save slot.");
        if (args.Length == 2 && !probe && mode != SaveSwitch)
            return RejectUsage($"Unknown switch '{mode}'.");
        string? target = null;
        if (args.Length == 2 && !TryResolvePath(mode, args[1], probe, out target, out var problem))
            return RejectUsage(problem);
        var scriptedPad = false;
        var padFolder = Environment.GetEnvironmentVariable("FAR_CLAIM_VIRTUAL_PAD");
#if FAR_CLAIM_PLAYTEST
        scriptedPad = !string.IsNullOrWhiteSpace(padFolder);
#else
        // A moderated session must stay headless and muted. Never fall back to a visible game with sound.
        if (!string.IsNullOrWhiteSpace(padFolder))
        {
            Console.Error.WriteLine("FAR_CLAIM_VIRTUAL_PAD needs a playtest build (-p:FarClaimPlaytest=true).");
            return UsageExitCode;
        }
#endif
        // Probes and scripted playtests leave the user's foreground app and keyboard focus alone.
        if ((probe || scriptedPad) && OperatingSystem.IsMacOS())
            Environment.SetEnvironmentVariable("SDL_MAC_BACKGROUND_APP", "1");
        var phase = "startup";
        try
        {
            int status;
            using (var game = new FarClaimGame(probe ? target : null, probeMode, mode == SaveSwitch ? target : null, demo && !probe, group))
            {
                try
                {
                    game.Run();
                    status = game.ProbeExitCode;
                }
                catch (Exception exception) when (probe && !Debugger.IsAttached)
                {
                    ReportFault(mode, "run", exception);
                    status = FaultExitCode;
                }
                phase = "shutdown";
            }
            return PortableStatus(status);
        }
        catch (Exception exception) when (probe && !Debugger.IsAttached)
        {
            ReportFault(mode, phase, exception);
            return FaultExitCode;
        }
    }

    private static bool TryResolvePath(string mode, string operand, bool directory, out string path, out string problem)
    {
        path = "";
        problem = "";
        var kind = directory ? "directory" : "save filename";
        if (string.IsNullOrWhiteSpace(operand))
        {
            problem = $"{mode} needs a {kind}. The argument was empty ({operand.Length} characters).";
            return false;
        }
        if (operand is "--only" or CaptureSwitch or BenchmarkSwitch or PlaytestSwitch or OpeningSwitch or PromoSwitch or AudioSwitch or SaveSwitch)
        {
            problem = $"{mode} needs a {kind}. Got the switch '{operand}'.";
            return false;
        }
        try
        {
            path = Path.GetFullPath(operand);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or
            PathTooLongException or SecurityException)
        {
            problem = $"{mode} cannot use '{operand}'. {exception.Message}";
            return false;
        }
        if (directory && File.Exists(path))
        {
            problem = $"{mode} requires a directory. '{path}' is an existing file.";
            return false;
        }
        if (!directory && (Directory.Exists(path) || Path.EndsInDirectorySeparator(path)))
        {
            problem = $"{mode} requires a save filename. '{path}' names a directory.";
            return false;
        }
        return true;
    }

    private static int PortableStatus(int status) =>
        !OperatingSystem.IsWindows() && status != 0 && (status & PosixStatusMask) == 0 ? PosixStatusCeiling : status;

    // Run by the playtest launcher after the game exits. Seals a deep-probe session the game could not seal itself
    // (killed, native crash). A session the game already sealed is left untouched.
    private static int SealProbe(string sessionDirectory, string exitText)
    {
        if (!int.TryParse(exitText, out var exitCode)) return RejectUsage($"Exit code '{exitText}' is not a number.");
        var manifest = Path.Combine(sessionDirectory, "manifest.json");
        if (!File.Exists(manifest))
        {
            WriteError($"No deep-probe manifest at {manifest}.");
            return 1;
        }
        try
        {
            Console.WriteLine(DeepProbe.SealInterrupted(sessionDirectory, exitCode)
                ? $"Sealed interrupted session {sessionDirectory} (exit {exitCode})."
                : $"Session {sessionDirectory} was already sealed by the game.");
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
        {
            WriteError($"Could not seal {sessionDirectory}: {exception.Message}");
            return 1;
        }
    }

    private static int RejectUsage(string problem)
    {
        WriteError(problem);
        WriteError(Usage);
        return UsageExitCode;
    }

    private static void ReportFault(string mode, string phase, Exception exception) =>
        WriteError($"FarClaim.Desktop: {mode} aborted during {phase}; exiting with status {FaultExitCode}. {exception}");

    private static void WriteError(string text)
    {
        try
        {
            Console.Error.WriteLine(text);
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
