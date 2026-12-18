using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool firstRunGlyphPlayStation;

    private void DrawFirstRunPicker()
    {
        Surface(new(216, 123, 1008, 655), Cyan);
        draw.Head("How do you want to fly?", 273, 168, 52, Ink.Text);
        Label("PICK A CONTROL SCHEME    /    CHANGE ANY TIME IN SETTINGS → INPUT OPTIONS", 275, 251, Cyan);

        var padConnected = lastGamepad.IsConnected;
        var padHint = firstRunGlyphPlayStation ? "L1 brake · L2 cut" : "LB brake · LT cut";
        const int cardY = 310;
        const int cardW = 288;
        const int cardH = 200;
        const int gap = 24;
        var cards = new (string Label, string Description, Action Choose)[]
        {
            ("CLASSIC KEYBOARD", "A/D turn · W thrust · Space brake. Q survey · R cut · E dock.",
                SkipFirstRun),
            ("KEYBOARD + MOUSE", "W/S thrust and reverse · A/D strafe · arrows turn. Mouse aims · LMB cut · RMB fire.",
                () => ChooseFirstRun(ControlScheme.KeyboardMouse)),
            ("CONTROLLER", padConnected ? $"RS aim · LS up thrusts forward. {padHint}. D-pad to choose."
                : "Connect a pad, then pick this card. Glyph family chosen below.",
                () => ChooseFirstRun(null, firstRunGlyphPlayStation ? "playstation" : "xbox"))
        };

        for (var i = 0; i < cards.Length; i++)
        {
            var (label, description, choose) = cards[i];
            var x = 274 + i * (cardW + gap);
            var rect = new Rectangle(x, cardY, cardW, cardH);
            Control(rect, $"FIRST RUN {label}", choose,
                glyph: Mark.Pilot, primaryFocus: i == (controllerActive ? 2 : 0),
                visible: label, accessibleText: $"{label}. {description}");
            DrawGuideParagraph(description, x + 12, cardY + 130, cardW - 24, 13, Ink.Text);
        }

        var glyphY = cardY + cardH + 20;
        Control(new(274 + 2 * (cardW + gap), glyphY, cardW, 36), "FIRST RUN GLYPH FAMILY", () =>
        {
            firstRunGlyphPlayStation = !firstRunGlyphPlayStation;
        }, selected: firstRunGlyphPlayStation, style: ControlStyle.Toggle,
            visible: firstRunGlyphPlayStation ? "GLYPHS · PLAYSTATION" : "GLYPHS · XBOX");

        Control(new(274, 673, 288, 49), "SKIP · USE CLASSIC", SkipFirstRun, glyph: Mark.Menu);
    }

    private void SkipFirstRun() => ChooseFirstRun(ControlScheme.Classic);

    private void ChooseFirstRun(ControlScheme? scheme, string glyphFamily = "xbox")
    {
        settings.FirstRunCompleted = true;
        settings.GlyphFamily = glyphFamily;
        if (scheme is not null) ApplyKeyboardScheme(scheme);
        ApplyPadPreset(PadPresetInfo.Standard);
        SaveGameSettings();
        Navigate(Deck.Setup);
    }
}
