using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FlightEffects
{
    private const int BeamLimit = 100;
    private const int IntakeLimit = 14;
    private const float BeamSeconds = .048f;
    private const float IntakeSeconds = .26f;

    private record struct BeamMark(ShipId? Source, BeamLane Lane, BeamOutcome Outcome, Vector2 From, Vector2 To,
        Color Tint, float Left, float ChipDelay, bool Soft);
    private record struct IntakeMark(Vector2 Center, Vector2 Outward, Color Tint, float Left, bool Soft);

    private readonly List<BeamMark> beams = new(BeamLimit);
    private readonly List<IntakeMark> intakes = new(IntakeLimit);
    private float haulPhase;

    private static bool WorkingFace(BeamOutcome outcome) =>
        outcome is BeamOutcome.RockCut or BeamOutcome.PrecisionCut or BeamOutcome.StripCut;

    public float ToolCue(ShipId ship)
    {
        foreach (var beam in beams)
            if (beam.Source == ship) return MathHelper.Clamp(beam.Left * 45, 0, 1);
        return 0;
    }

    private bool HasMiningEmission
    {
        get
        {
            foreach (var beam in beams)
                if (!beam.Soft && WorkingFace(beam.Outcome)) return true;
            return false;
        }
    }

    private void ClearMiningEffects()
    {
        beams.Clear();
        intakes.Clear();
        haulPhase = 0;
    }

    private void ReceiveBeam(Signal signal, Vector2 from, Vector2 to, Color material, bool soft)
    {
        var slot = -1;
        var centered = signal.Lane == BeamLane.Center;
        for (var i = beams.Count - 1; i >= 0; i--)
        {
            var mark = beams[i];
            if (mark.Source != signal.Source) continue;
            // The same tool can switch between a centered assay and the two independent fork rays.
            if (signal.Emitter == Module.ForkCutter && (mark.Lane == BeamLane.Center) != centered) beams.RemoveAt(i);
        }
        for (var i = 0; i < beams.Count; i++)
        {
            if (beams[i].Source != signal.Source || beams[i].Lane != signal.Lane) continue;
            slot = i;
            break;
        }
        if (slot < 0 && beams.Count == BeamLimit) return;

        var tint = signal.Beam switch
        {
            BeamOutcome.CargoPull => ToolColor(Module.HaulBeam, Ink.Cyan),
            BeamOutcome.PrecisionCut => Ink.Mint,
            BeamOutcome.CorePulse => Ink.Mix(Ink.Amber, Ink.Mint, .4f),
            BeamOutcome.HullStop => Ink.Mix(Ink.Amber, Ink.Dim, .56f),
            _ => Ink.Mix(Ink.Amber, material, .30f)
        };
        var chipDelay = slot < 0 ? 0 : beams[slot].ChipDelay;
        var delta = from - to;
        var length = delta.Length();
        if (length > 5 && chipDelay <= 0 && WorkingFace(signal.Beam))
        {
            var eject = delta / length;
            var at = to + eject * 4;
            var precision = signal.Beam == BeamOutcome.PrecisionCut;
            Burst(at, Ink.Mix(material, Ink.Amber, .42f), soft || precision ? 1 : 3,
                precision ? 45 : 81, soft ? .17f : .26f, precision || soft ? 1.3f : 1.7f,
                NoticeKind.Beam, eject, precision ? .22f : .62f);
            chipDelay = soft ? .12f : .053f;
        }
        var beam = new BeamMark(signal.Source, signal.Lane, signal.Beam, from, to, tint, BeamSeconds, chipDelay, soft);
        if (slot >= 0) beams[slot] = beam;
        else beams.Add(beam);
    }

    private void ReceiveCutRelease(Vector2 contact, Vector2 emitter, Color material, bool soft)
    {
        var offset = emitter - contact;
        var direction = offset.LengthSquared() > 1 ? Vector2.Normalize(offset) : Vector2.Zero;
        var exposed = contact + direction * 5;
        Burst(exposed, Ink.Mix(material, Ink.Amber, .35f), soft ? 3 : 11, soft ? 45f : 118f,
            soft ? .21f : .42f, soft ? 1.7f : 2.7f, NoticeKind.Break, direction, .91f);
    }

    private void ReceiveIntake(Vector2 cargo, Vector2 ship, Color material, bool soft)
    {
        if (intakes.Count == IntakeLimit) intakes.RemoveAt(0);
        var offset = cargo - ship;
        var outward = offset.LengthSquared() > 1e-5f ? Vector2.Normalize(offset) : Vector2.UnitX;
        intakes.Add(new(ship, outward, Ink.Mix(Ink.Amber, material, .26f), IntakeSeconds, soft));
    }

    private void UpdateMiningEffects(float dt)
    {
        haulPhase = (haulPhase + dt * .93f) % 1f;
        for (var i = beams.Count - 1; i >= 0; i--)
        {
            var beam = beams[i];
            beam.Left -= dt;
            beam.ChipDelay -= dt;
            if (beam.Left <= 0) beams.RemoveAt(i);
            else beams[i] = beam;
        }
        for (var i = intakes.Count - 1; i >= 0; i--)
        {
            var intake = intakes[i];
            intake.Left -= dt;
            if (intake.Left <= 0) intakes.RemoveAt(i);
            else intakes[i] = intake;
        }
    }

    private void DrawMiningEmission(Drawing draw, Matrix projection, Rectangle safe)
    {
        foreach (var beam in beams)
        {
            if (beam.Soft || !WorkingFace(beam.Outcome)) continue;
            var delta = beam.From - beam.To;
            var length = delta.Length();
            if (length < 8) continue;
            var point = beam.To + delta * (5 / length);
            var reveal = RevealProjected(point, projection, safe, 7, projection.M11);
            if (reveal > 0)
                draw.Glow(point, 10, Ink.Alpha(beam.Tint, (int)(62 * reveal * Math.Min(1, beam.Left * 40))));
        }
    }

    private void DrawMiningEffects(Drawing draw, Matrix projection, Rectangle safe, bool sparse, ShipId? toolShip, float toolInset)
    {
        foreach (var mark in beams)
        {
            var delta = mark.To - mark.From;
            var length = delta.Length();
            if (length < .1f) continue;
            var axis = delta / length;
            var inset = toolShip.HasValue && mark.Source == toolShip ? Math.Max(0, toolInset) : 0;
            length -= inset;
            if (length < .1f) continue;
            var beam = mark with { From = mark.From + axis * inset };
            var side = new Vector2(-axis.Y, axis.X);
            var end = beam.Outcome == BeamOutcome.OpenRay ? beam.From + axis * Math.Min(64, length) : beam.To;
            var reveal = Math.Min(RevealProjected(beam.From, projection, safe, 5, projection.M11),
                RevealProjected(end, projection, safe, 8, projection.M11));
            if (reveal <= 0) continue;
            var light = reveal * Math.Min(1, beam.Left * 40) * (beam.Soft ? .65f : 1);
            if (beam.Outcome == BeamOutcome.CargoPull)
            {
                DrawHaulRay(draw, beam, axis, side, length, light, sparse);
                continue;
            }
            if (beam.Outcome == BeamOutcome.OpenRay)
            {
                var mid = Vector2.Lerp(beam.From, end, .43f);
                draw.Line(beam.From, mid, Ink.Alpha(beam.Tint, (int)(151 * light)), 2);
                draw.Line(mid, end, Ink.Alpha(beam.Tint, (int)(77 * light)), .9f);
                continue;
            }
            DrawContactRay(draw, beam, axis, side, length, light, sparse);
            if (toolShip.HasValue && mark.Source == toolShip && WorkingFace(beam.Outcome) && !sparse)
            {
                // The inward chevrons sit behind the hot point, leaving the face visible.
                var pixel = 1 / Math.Max(.1f, projection.M11);
                var rim = Ink.Alpha(Ink.Mint, (int)(226 * light));
                var tip = beam.To + axis * (3 * pixel);
                for (var sign = -1; sign <= 1; sign += 2)
                {
                    var wing = beam.To + side * (sign * 5 * pixel) - axis * (2 * pixel);
                    draw.Line(wing, tip, Ink.Alpha(Ink.Background, (int)(188 * light)), 3 * pixel);
                    draw.Line(wing, tip, rim, 1.4f * pixel);
                }
                draw.Line(beam.To - axis * (4 * pixel), beam.To, Ink.Alpha(Ink.Text, (int)(245 * light)), 2.4f * pixel);
                if (!beam.Soft && length > 30)
                {
                    var progress = haulPhase * 2 % 1;
                    var from = beam.From + axis * ((length - 12) * progress);
                    draw.Line(from, from + axis * 10, Ink.Alpha(Ink.Text, (int)(220 * light)), 1.6f * pixel);
                }
            }
        }
        foreach (var intake in intakes)
        {
            var reveal = RevealProjected(intake.Center, projection, safe, 28, projection.M11);
            if (reveal <= 0) continue;
            var across = new Vector2(-intake.Outward.Y, intake.Outward.X);
            var fade = intake.Left / IntakeSeconds;
            var mouth = intake.Center + intake.Outward * (14 + (intake.Soft ? 2 : 10 * fade));
            var edge = Ink.Alpha(intake.Tint, (int)((intake.Soft ? 140 : 225) * fade * reveal));
            for (var side = -1; side <= 1; side += 2)
            {
                var corner = mouth + across * (side * (6 + 6 * fade));
                draw.Line(corner, corner - intake.Outward * 7, edge, 1.8f);
                draw.Line(corner, corner - across * (side * 4), edge, 1.8f);
            }
        }
    }

    private void DrawHaulRay(Drawing draw, BeamMark beam, Vector2 axis, Vector2 across, float distance,
        float light, bool sparse)
    {
        draw.Line(beam.From, beam.To, Ink.Alpha(beam.Tint, (int)(112 * light)), 1.45f);
        if (distance < 26) return;
        var count = sparse || beam.Soft ? 3 : 5;
        var color = Ink.Alpha(beam.Tint, (int)(213 * light));
        for (var i = 0; i < count; i++)
        {
            // The tips travel back along the admitted ray. Both arms stay on the emitter side of the contact.
            var progress = (i + (beam.Soft ? .5f : 1f - haulPhase)) / count;
            var point = beam.From + axis * (7 + (distance - 19) * progress);
            draw.Line(point, point + axis * 5 + across * 3, color, 1.5f);
            draw.Line(point, point + axis * 5 - across * 3, color, 1.5f);
        }
    }

    private static void DrawContactRay(Drawing draw, BeamMark beam, Vector2 axis, Vector2 across, float distance,
        float light, bool sparse)
    {
        var working = WorkingFace(beam.Outcome);
        var width = beam.Outcome switch
        {
            BeamOutcome.StripCut => 4.1f,
            BeamOutcome.PrecisionCut => 1.35f,
            BeamOutcome.CorePulse => 2.6f,
            BeamOutcome.RockCut when beam.Lane == BeamLane.Center => 2.5f,
            _ => 1.7f
        };
        var end = beam.To - axis * Math.Min(distance * .25f, 5);
        if (working && !beam.Soft && !sparse)
        {
            draw.Line(beam.From, end, Ink.Alpha(beam.Tint, (int)(20 * light)), width * 4.8f);
            draw.Line(beam.From, end, Ink.Alpha(beam.Tint, (int)(62 * light)), width * 2.1f);
        }
        draw.Line(beam.From, end, Ink.Alpha(beam.Tint, (int)((working ? 197 : 145) * light)), width);

        if (distance < 9) return;
        var hot = Ink.Mix(beam.Tint, Color.White, working && !beam.Soft ? .38f : .10f);
        var contact = Ink.Alpha(hot, (int)((working ? 241 : 179) * light));
        draw.Line(end, beam.To, contact, working ? Math.Min(width, 2.2f) : 1.3f);

        // Keep the shoulders behind the end of the ray. A bright disc here obscures the cut.
        var shoulder = beam.To - axis * 6;
        var wing = beam.Outcome == BeamOutcome.StripCut ? 5 : 3;
        if (working || beam.Outcome == BeamOutcome.CorePulse || beam.Outcome == BeamOutcome.CargoPush)
        {
            draw.Line(shoulder + across * wing, beam.To, contact, 1.4f);
            draw.Line(shoulder - across * wing, beam.To, contact, 1.4f);
        }
        else draw.Line(shoulder - across * wing, shoulder + across * wing, contact, 1.5f);
    }
}
