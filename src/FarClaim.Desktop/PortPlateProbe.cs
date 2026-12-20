using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawAssemblyPlate()
    {
        const Banner builder = Banner.Freehold;
        var hybrid = new ShipAssembly(Hull.Frigate, Hull.Surveyor, Hull.Miner, Hull.Hauler, Hull.Capital);
        var model = art.Preview(builder, hybrid);
        if (model != art.Preview(builder, hybrid) || hybrid.Exhaust(-1) != ShipAssembly.Stock(Hull.Hauler).Exhaust(-1))
            throw new InvalidOperationException("The draft did not retain its engine sockets or cached appearance.");

        draw.Begin();
        draw.Head("Mixed assembly", 64, 43, 44, Ink.Text);
        Label("FREEHOLD  /  FIVE INTERCHANGEABLE SECTIONS", 65, 99, Ink.Dim);
        var row = 0;
        void Donor(Hull hull, string slot)
        {
            var y = 199 + row++ * 127;
            draw.Rect(64, y - 61, 463, 1, Ink.Line);
            draw.Sprite(art.Ship(builder, hull), new(146, y), 122, 122, 0, Color.White);
            Label(slot, 254, y - 28, Cyan);
            draw.Head(Catalog.Ship(hull).Name, 254, y - 5, 28, Ink.Text);
        }
        Donor(hybrid.Keel, "KEEL");
        Donor(hybrid.Port, "PORT");
        Donor(hybrid.Starboard, "STARBOARD");
        Donor(hybrid.Engines, "ENGINES");
        Donor(hybrid.Bridge, "BRIDGE");
        DrawGrid(new(568, 138, 786, 635), Cyan, 48);
        draw.Sprite(model, new(958, 480), 628, 628, -.17f, Color.White);
        draw.End();
    }

    private void DrawPortPlate()
    {
        draw.Begin();
        draw.Head("Houses of the frontier", 64, 43, 44, Ink.Text);
        Label($"CHART {campaign.State.Seed}  /  YARDS AND OUTPOSTS", 65, 99, Ink.Dim);
        foreach (var owner in Catalog.Banners)
        {
            var profile = campaign.Of(owner).Profile!;
            var x = 221 + (int)owner * 333;
            draw.Center(profile.Name.ToUpperInvariant(), new(x, 178), 21, Procedural.Banners[(int)owner]);
            draw.Center(($"{Catalog.Faction(owner).ShortName} · {profile.Focus}").ToUpperInvariant(), new(x, 211), 15, Ink.Dim);
            draw.Sprite(art.Station(owner, Procedural.PortFrame.Shipyard), new(x, 395), 315, 315, 0, Color.White);
            draw.Rect(x - 133, 568, 266, 1, Ink.Line);
            draw.Sprite(art.Station(owner, Procedural.PortFrame.Array), new(x, 698), 210, 210, 0, Color.White);
        }
        draw.End();
    }

    private readonly List<Texture2D> architecturePreviews = [];

    private void DrawArchitecturePlate()
    {
        draw.Begin();
        draw.Head("Station architecture", 64, 43, 44, Ink.Text);
        Label("FIVE HOUSE SPECIALIZATIONS  /  STANDARD DOCKING LOCK", 65, 99, Ink.Dim);
        foreach (var focus in Enum.GetValues<FactionFocus>())
        {
            var i = (int)focus;
            if (architecturePreviews.Count == i) architecturePreviews.Add(art.ArchitecturePreview(focus));
            var x = i < 3 ? 275 + 445 * i : 498 + 445 * (i - 3);
            var y = i < 3 ? 283 : 631;
            draw.Sprite(architecturePreviews[i], new(x, y), 326, 326, 0, Color.White);
            draw.Center(focus.ToString().ToUpperInvariant(), new(x, y + 159), 18, Ink.Mint);
        }
        draw.End();
    }

    private void DrawEquipmentPlate()
    {
        draw.Begin();
        draw.Head("Fleet equipment", 64, 43, 44, Ink.Text);
        Label("LINKED BATTERIES  /  CUTTER ARRAYS  /  CARGO RACKS", 65, 99, Ink.Dim);
        Hull[] examples = [Hull.Escort, Hull.Frigate, Hull.Capital, Hull.Miner, Hull.Dredger, Hull.Lighter];
        for (var i = 0; i < examples.Length; i++)
        {
            var hull = examples[i];
            var bank = Catalog.Mounts(hull);
            var x = 269 + i % 3 * 450;
            var y = 282 + i / 3 * 350;
            yardModel.Banner = Banner.Freehold;
            yardModel.Hull = hull;
            yardModel.Fit = Catalog.DefaultFit(hull);
            DrawShipAssembly(yardModel, new(x, y), 350, 0, true);
            draw.Center(Catalog.Ship(hull).Name.ToUpperInvariant(), new(x, y + 127), 19, Ink.Text);
            draw.Center($"{bank.Guns} GUN · {bank.Cutters} CUT · {bank.Utilities} UTIL · {yardModel.Capacity} T",
                new(x, y + 155), 15, Ink.Mint);
        }
        draw.End();
    }
}
