using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private void DrawCoreReadout(Rock rock)
    {
        var energy = campaign.State.PulseTarget == rock.Id ? campaign.State.PulseEnergy : 0;
        var low = Campaign.BandStart(rock);
        var high = Campaign.BandEnd(rock);
        var active = energy > 0;
        var inBand = energy >= low && energy <= high;
        var tint = energy > high ? Ink.Red : inBand ? Ink.Mint : Ink.Amber;
        Section($"G{rock.Grade} · {rock.Units} T {ShortMaterial(rock.Material)}", 1015, 749, Cyan, Mark.Prospect);
        draw.Right($"CORE {Campaign.CoreYield(rock)} T · {Math.Min(rock.Units, rock.TraceRemaining)} TRACE", 1382, 749, 14, Ink.Text);
        var action = energy > high ? "Release X to cool" : inBand ? "Steady cut" : "X + SPACE   Steady pulse";
        draw.Head(action, 1015, 770, 25, tint);
        draw.Right($"{rock.NotchTicks * 100 / Campaign.SplitTicks}% SPLIT", 1382, 776, 14, Ink.Text);
        draw.Rect(1015, 802, 366, 10, Ink.Line);
        draw.Rect(1015 + low * 3.66f, 802, (high - low) * 3.66f, 10, Ink.Mint);
        draw.Rect(1015 + high * 3.66f, 802, (100 - high) * 3.66f, 10, Ink.Alpha(Ink.Red, 125));
        draw.Rect(1015 + energy * 3.66f, 799, 3, 16, Ink.Text);
        draw.Text(active ? $"POWER {energy:0}% · KEEP {low}-{high}% · 100% VENTS" : "R CUT   Z TRACE   T STRIP / LOSS", 1015, 823, 15, Ink.Text);
    }
}
