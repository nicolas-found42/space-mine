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
            Label(name, 62, y + 12, Ink.Text);
            Cycler(new(218, y, 195, 39), material.ToString().ToUpperInvariant(), () => Draft = Draft with { Frame = next });
            var effect = ShipFrame.Section(material);
            Label($"{effect.Mass:+0;-0;0} t   /   {effect.Cooling:+0;-0;0} cooling   /   {effect.Draw} power   /   {effect.Price} cr", 440, y + 12, Ink.Text);
        }
        Section("BOW", 423, frame.Bow, frame with { Bow = NextEnum(frame.Bow) });
        Section("SPINE", 480, frame.Spine, frame with { Spine = NextEnum(frame.Spine) });
        Section("STERN", 537, frame.Stern, frame with { Stern = NextEnum(frame.Stern) });
        var total = frame.Total();
        Label($"TOTAL   ·   {total.Mass:+0;-0;0} T   ·   {total.Cooling:+0;-0;0} COOLING   ·   {total.Draw} POWER   ·   {total.Price} CR", 62, 604, Ink.Text);
        Button(new(62, 654, 183, 39), "MATCH BOW", () => Draft = Draft with { Frame = frame with { Spine = frame.Bow, Stern = frame.Bow } });
        Button(new(254, 654, 213, 39), "RESET MATERIALS", () => Draft = Draft with { Frame = frame with { Bow = default, Spine = default, Stern = default } });
        Button(new(476, 654, 158, 39), "HULL SECTIONS", () => sectionsPage = true);
        Button(new(643, 654, 136, 39), "HULL LAYOUT", () => layoutPage = true);
        Button(new(788, 654, 177, 39), "BACK TO PARTS", () => framePage = false);
    }

    private static Color FramePlateTint(Framing material) => material switch
    {
        Framing.Ceramic => new(249, 237, 207),
        Framing.Laminate => new(157, 213, 206),
        Framing.Carbon => new(112, 128, 144),
        _ => new(211, 218, 223)
    };

    private void DrawFramePlates(Ship ship, Vector2 center, Vector2 forward, Vector2 across, float size)
    {
        var frame = ship.Fit.Frame;
        var heading = MathF.Atan2(forward.Y, forward.X);
        void Plate(Framing section, float station)
        {
            if (section == Framing.Alloy) return;
            for (var side = -1; side <= 1; side += 2)
            {
                var socket = art.FrameSocket(ship, side, station);
                var midpoint = center + forward * socket.X + across * socket.Y;
                draw.Sprite(art.ModularDeck, midpoint, size * .124f, size * .054f, heading,
                    FramePlateTint(section), Procedural.DeckRegion(DeckPart.FramePlate));
            }
        }
        Plate(frame.Bow, .34f);
        Plate(frame.Spine, -.03f);
        Plate(frame.Stern, -.57f);
    }
}
