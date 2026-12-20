using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

// A scripted controller for moderated agent playtests. Playtest archives enable it only when
// FAR_CLAIM_VIRTUAL_PAD names a folder. A participant tool drops numbered commands in inbox/;
// each one holds a controller state for a duration. The campaign runs only while a command plays,
// so a slow participant sees the same frames as a player with ordinary reaction time.
// After the command and its settle time, the game writes outbox/<id>.png and outbox/<id>.json.
internal sealed class VirtualPad
{
    private sealed record Step(Buttons Buttons, Vector2 Left, Vector2 Right, float LeftTrigger, float RightTrigger, double Seconds);

    private readonly Queue<Step> steps = new();
    private double stepLeft;
    private double settleLeft;
    private string? command;

    private VirtualPad(string folder, string name, string identifier)
    {
        Folder = folder;
        Name = name;
        Identifier = identifier;
        Directory.CreateDirectory(Path.Combine(folder, "inbox"));
        Directory.CreateDirectory(Path.Combine(folder, "outbox"));
    }

    public string Folder { get; }
    public string Outbox => Path.Combine(Folder, "outbox");
    public string Name { get; }
    public string Identifier { get; }
    public GamePadState State { get; private set; } = Released;
    public bool Idle => command is null;
    public string? CaptureName { get; private set; }

    private static GamePadState Released => new(default, default, 0, 0, (Buttons)0);

    public static VirtualPad? FromEnvironment()
    {
#if FAR_CLAIM_PLAYTEST
        var folder = Environment.GetEnvironmentVariable("FAR_CLAIM_VIRTUAL_PAD");
        if (string.IsNullOrWhiteSpace(folder)) return null;
        var name = Environment.GetEnvironmentVariable("FAR_CLAIM_VIRTUAL_PAD_NAME");
        var identifier = Environment.GetEnvironmentVariable("FAR_CLAIM_VIRTUAL_PAD_ID");
        return new VirtualPad(Path.GetFullPath(folder), name ?? (identifier is null ? "DualSense Wireless Controller" : ""),
            identifier ?? (name is null ? "030000004c050000e60c000000010000" : ""));
#else
        return null;
#endif
    }

    public static VirtualPad ForProbe(string folder, string name, string identifier) => new(folder, name, identifier);

    // Returns true while the campaign should advance this frame.
    public bool Advance(double seconds)
    {
        if (CaptureName is not null) return false;
        if (command is null && !Load()) return false;
        if (steps.Count > 0)
        {
            var step = steps.Peek();
            State = new GamePadState(new GamePadThumbSticks(step.Left, step.Right),
                new GamePadTriggers(step.LeftTrigger, step.RightTrigger), new GamePadButtons(step.Buttons & ~DPad),
                new GamePadDPad(Pressed(step.Buttons, Buttons.DPadUp), Pressed(step.Buttons, Buttons.DPadDown),
                    Pressed(step.Buttons, Buttons.DPadLeft), Pressed(step.Buttons, Buttons.DPadRight)));
            stepLeft -= seconds;
            if (stepLeft <= 0)
            {
                steps.Dequeue();
                stepLeft = steps.TryPeek(out var next) ? next.Seconds : 0;
            }
            return true;
        }
        State = Released;
        var advanceTime = settleLeft > 0;
        settleLeft -= seconds;
        if (settleLeft <= 0) CaptureName = command;
        return advanceTime;
    }

    private const Buttons DPad = Buttons.DPadUp | Buttons.DPadDown | Buttons.DPadLeft | Buttons.DPadRight;

    private static ButtonState Pressed(Buttons held, Buttons button) =>
        (held & button) != 0 ? ButtonState.Pressed : ButtonState.Released;

    public void Captured(string? error = null)
    {
        var id = CaptureName ?? command ?? "unknown";
        var picture = Path.Combine(Folder, "outbox", id + ".png");
        WriteResult(id, error is null ? new { screenshot = picture } : new { error });
        CaptureName = null;
        command = null;
    }

    private bool Load()
    {
        var inbox = Path.Combine(Folder, "inbox");
        var next = Directory.EnumerateFiles(inbox, "*.json").Order(StringComparer.Ordinal).FirstOrDefault();
        if (next is null) return false;
        var id = Path.GetFileNameWithoutExtension(next);
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(next));
            File.Delete(next);
            var root = document.RootElement;
            steps.Clear();
            if (root.TryGetProperty("steps", out var list))
                foreach (var item in list.EnumerateArray())
                    steps.Enqueue(ReadStep(item));
            settleLeft = root.TryGetProperty("settle_ms", out var settle) ? Math.Clamp(settle.GetDouble(), 0, 10_000) / 1000 : .5;
            stepLeft = steps.TryPeek(out var first) ? first.Seconds : 0;
            command = id;
            return true;
        }
        catch (Exception exception) when (exception is JsonException or IOException or InvalidOperationException or
            FormatException or ArgumentException or KeyNotFoundException)
        {
            if (File.Exists(next)) File.Delete(next);
            WriteResult(id, new { error = exception.Message });
            return false;
        }
    }

    private static Step ReadStep(JsonElement item)
    {
        var held = (Buttons)0;
        if (item.TryGetProperty("buttons", out var names))
            foreach (var name in names.EnumerateArray())
                held |= ButtonNamed(name.GetString() ?? "");
        Vector2 Stick(string key)
        {
            if (!item.TryGetProperty(key, out var pair)) return Vector2.Zero;
            if (pair.GetArrayLength() != 2) throw new FormatException($"Expected two coordinates for {key}.");
            return Clamp(new Vector2(pair[0].GetSingle(), pair[1].GetSingle()));
        }
        float Trigger(string key) => item.TryGetProperty(key, out var value) ? Math.Clamp(value.GetSingle(), 0, 1) : 0;
        var seconds = item.TryGetProperty("ms", out var ms) ? Math.Clamp(ms.GetDouble(), 0, 30_000) / 1000 : .1;
        return new Step(held, Stick("left"), Stick("right"), Trigger("lt"), Trigger("rt"), seconds);
    }

    private static Vector2 Clamp(Vector2 value) => value.LengthSquared() > 1 ? Vector2.Normalize(value) : value;

    // Accept the physical names a player would read on either controller.
    public static Buttons ButtonNamed(string name) => name.ToLowerInvariant() switch
    {
        "a" or "cross" => Buttons.A,
        "b" or "circle" => Buttons.B,
        "x" or "square" => Buttons.X,
        "y" or "triangle" => Buttons.Y,
        "lb" or "l1" => Buttons.LeftShoulder,
        "rb" or "r1" => Buttons.RightShoulder,
        "ls" or "l3" => Buttons.LeftStick,
        "rs" or "r3" => Buttons.RightStick,
        "view" or "back" or "create" or "share" => Buttons.Back,
        "menu" or "start" or "options" => Buttons.Start,
        "guide" or "ps" or "home" => Buttons.BigButton,
        "up" => Buttons.DPadUp,
        "down" => Buttons.DPadDown,
        "left" => Buttons.DPadLeft,
        "right" => Buttons.DPadRight,
        _ => throw new FormatException($"Unknown button '{name}'.")
    };

    private void WriteResult(string id, object result)
    {
        var path = Path.Combine(Folder, "outbox", id + ".json");
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(result));
        File.Move(temporary, path, overwrite: true);
    }
}
