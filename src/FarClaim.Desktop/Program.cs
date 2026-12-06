namespace FarClaim.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--audio-probe"]) return FlightAudio.Probe();
        if (args.Length != 0 && (args.Length != 2 || args[0] is not ("--capture" or "--playtest")))
        {
            Console.Error.WriteLine("Usage: FarClaim.Desktop [--capture directory | --playtest directory | --audio-probe]");
            return 2;
        }
        if (args.Length == 2 && OperatingSystem.IsMacOS())
            Environment.SetEnvironmentVariable("SDL_MAC_BACKGROUND_APP", "1");
        using var game = new FarClaimGame(args.Length == 2 ? args[1] : null, args.Length == 2 && args[0] == "--playtest");
        game.Run();
        return game.ProbeExitCode;
    }
}
