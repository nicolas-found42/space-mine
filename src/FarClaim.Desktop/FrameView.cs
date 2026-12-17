using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawFrame()
    {
        var frame = Draft.Frame;
        draw.Head("Frame materials", 62, 355, 29, Ink.Text);
        Label("Effects relative to factory alloy. Select a section to change material.", 62, 395);
        void Section(string name, int y, Framing material, ShipFrame next)
        {
            Label(name, 62, y + 12);
            Button(new(218, y, 195, 39), material.ToString().ToUpperInvariant(), () => Draft = Draft with { Frame = next });
            var effect = ShipFrame.Section(material);
            Label($"{effect.Mass:+0;-0;0} t   /   {effect.Cooling:+0;-0;0} cooling   /   {effect.Draw} power   /   {effect.Price} cr", 440, y + 12, Ink.Text);
        }
        Section("BOW", 423, frame.Bow, frame with { Bow = NextEnum(frame.Bow) });
        Section("SPINE", 480, frame.Spine, frame with { Spine = NextEnum(frame.Spine) });
        Section("STERN", 537, frame.Stern, frame with { Stern = NextEnum(frame.Stern) });
        var total = frame.Total();
        Label($"FRAME   /   {total.Mass:+0;-0;0} T   ·   {total.Cooling:+0;-0;0} COOLING   ·   {total.Draw} POWER   ·   {total.Price} CR", 62, 604, Ink.Amber);
        Button(new(62, 654, 253, 39), "MATCH BOW", () => Draft = Draft with { Frame = new(frame.Bow, frame.Bow, frame.Bow) });
        Button(new(326, 654, 253, 39), "RESET FRAME", () => Draft = Draft with { Frame = default });
        Button(new(590, 654, 136, 39), "HULL LAYOUT", () => layoutPage = true);
        Button(new(737, 654, 228, 39), "BACK TO PARTS", () => framePage = false);
    }

    private void DrawFramePlates(ShipFrame frame, Vector2 center, Vector2 forward, Vector2 across, float size)
    {
        void Plate(Framing section, float x)
        {
            if (section == Framing.Alloy) return;
            var tint = section switch { Framing.Ceramic => Ink.Text, Framing.Laminate => Ink.Mint, _ => Ink.Faint };
            for (var side = -1; side <= 1; side += 2)
            {
                var midpoint = center + forward * x + across * (.112f * side);
                draw.AaLine(midpoint - forward * .075f, midpoint + forward * .075f, Ink.Background, size * .057f);
                draw.AaLine(midpoint - forward * .065f, midpoint + forward * .065f, tint, size * .036f);
            }
        }
        Plate(frame.Bow, .19f);
        Plate(frame.Spine, 0);
        Plate(frame.Stern, -.19f);
    }
}
