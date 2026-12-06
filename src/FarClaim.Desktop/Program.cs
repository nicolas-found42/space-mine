namespace FarClaim.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--audio-probe"]) return FlightAudio.Probe();
        if (args.Length != 0 && (args.Length != 2 || args[0] is not ("--capture" or "--playtest" or "--opening-ui")))
        {
            Console.Error.WriteLine("Usage: FarClaim.Desktop [--capture directory | --playtest directory | --opening-ui directory | --audio-probe]");
            return 2;
        }
        if (args.Length == 2 && OperatingSystem.IsMacOS())
            Environment.SetEnvironmentVariable("SDL_MAC_BACKGROUND_APP", "1");
        var mode = args.FirstOrDefault() switch
        {
            "--capture" => ProbeMode.Capture,
            "--playtest" => ProbeMode.Campaign,
            "--opening-ui" => ProbeMode.Opening,
            _ => ProbeMode.None
        };
        using var game = new FarClaimGame(args.Length == 2 ? args[1] : null, mode);
        game.Run();
        return game.ProbeExitCode;
    }
}
