using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawFirstRunPicker()
    {
        Surface(new(190, 78, 1060, 744), Cyan);
        Section("FAR CLAIM   /   PILOT INDUCTION", 250, 117, Cyan, Mark.Pilot);
        draw.Head("How do you want to fly?", 248, 149, 48, Ink.Text);
        var connected = lastGamepad.IsConnected;
        var device = !connected ? "Connect a controller to begin" :
            controllerName.Length > 0 ? controllerName : $"{PadFamily.ToUpperInvariant()} controller";
        DrawTrimmed(device, 250, 227, 545, 16, connected ? Ink.Mint : Ink.Dim);
        Control(new(826, 215, 364, 40), "FIRST RUN GLYPH FAMILY", CycleGlyphFamily,
            visible: GlyphCaption, accessibleText: $"Button icons, {GlyphCaption}. Change family.");
        var panel = new Rectangle(250, 274, 940, 250);
        Control(panel, "FIRST RUN CONTROLLER", () => ChooseFirstRun(null), primaryFocus: connected,
            visible: "", accessibleText: "Controller recommended. Left stick points in menus and steers in flight. Right stick aims guns.");
        draw.Head("Controller", 282, 295, 34, Ink.Text);
        Label("RECOMMENDED", 550, 310, Ink.Amber);
        if (connected)
        {
            PadIcon(PadLabel(Buttons.A), 1005, 306);
            Label("SELECT", 1044, 308, Ink.Text);
        }
        void Guide(int x, int y, string key, string action)
        {
            PadIcon(key, x, y);
            DrawTrimmed(action, x + 46, y + 2, 342, 15, Ink.Text);
        }
        if (connected)
        {
            Section("IN MENUS", 283, 355, Cyan, Mark.Menu);
            Section("IN FLIGHT", 731, 355, Cyan, Mark.Pilot);
            Guide(284, 391, "LS", "Move the cursor");
            Guide(284, 434, PadLabel(Buttons.A), "Select");
            Guide(284, 477, PadLabel(Buttons.B), "Go back");
            Guide(730, 391, "LS", "Tilt to turn. Push to fly.");
            Guide(730, 434, PadLabel(Buttons.LeftShoulder), "Brake");
            Guide(730, 477, PadLabel(Buttons.Back), "Tap for Atlas. Hold for Command.");
        }
        else
        {
            Guide(284, 369, "LS", "Tilt to turn. Push to fly.");
            Guide(284, 414, "RS", "Aim guns within their arc");
            Guide(284, 459, PadLabel(Buttons.LeftShoulder), "Brake before contact");
            Guide(730, 369, PadLabel(Buttons.X), "Survey a rock");
            Guide(730, 414, PadLabel(Buttons.LeftTrigger), "Cut straight ahead");
            Guide(730, 459, PadLabel(Buttons.A), "Dock or select");
        }
        DrawTrimmed(connected ? "Prefer buttons? Use the D-pad to move between choices."
            : "Use a keyboard now or connect a controller. You can switch during play.", 252, 543, 940, 16, Ink.Text);
        Section("KEYBOARD OPTIONS", 250, 592, Cyan, Mark.Menu);
        Control(new(250, 626, 455, 55), "FIRST RUN CLASSIC KEYBOARD", () => ChooseFirstRun(ControlScheme.Classic),
            primaryFocus: !connected, visible: "CLASSIC KEYBOARD");
        Control(new(735, 626, 455, 55), "FIRST RUN KEYBOARD + MOUSE", () => ChooseFirstRun(ControlScheme.KeyboardMouse),
            visible: "KEYBOARD + MOUSE");
        if (!connected)
        {
            DrawGuideParagraph("A/D turn · W thrust · Space brake · Q survey · R cut · E dock.", 255, 695, 445, 14, Ink.Dim);
            DrawGuideParagraph("Move mouse to steer. W/S thrust or reverse · A/D strafe · LMB cut · RMB fire.", 741, 695, 442, 14, Ink.Dim);
        }
        Control(new(250, 757, 410, 42), "SKIP TUTORIAL", SkipFirstRun, shortcut: connected ? PadLabel(Buttons.B) : null, visible: "SKIP TUTORIAL");
        DrawTrimmed("You can return from Settings.", 741, 766, 446, 14, Ink.Dim);
    }

    private void SkipFirstRun() => ChooseFirstRun(controllerActive ? null : ControlScheme.Classic, skip: true);

    private void ChooseFirstRun(ControlScheme? scheme, bool skip = false)
    {
        settings.FirstRunCompleted = true;
        if (scheme is not null) ApplyKeyboardScheme(scheme);
        ApplyPadPreset(PadPresetInfo.Standard);
        settings.OfferTraining = !skip;
        settings.OnboardingEnabled = !skip;
        SaveGameSettings();
        Navigate(Deck.Setup);
        if (!skip) OpenTraining(beforeLaunch: true);
    }
}
