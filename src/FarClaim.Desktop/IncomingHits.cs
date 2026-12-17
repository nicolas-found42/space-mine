using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // A hit from a shooter the player cannot see leaves an arc at the edge of the flight view, on the line
    // from the flagship toward the shooter. The arc follows the shooter while it lives and stays in the
    // sector; otherwise it keeps the bearing the hit came from. A shooter inside the view needs no arc.
    private readonly record struct IncomingHit(ShipId? Shooter, Numerics Bearing, float Left, bool Heavy);
    private readonly record struct IncomingArc(Vector2 Center, float Radius, float Angle, float Sweep, Vector2 Edge);
    private readonly List<IncomingHit> incomingHits = new(IncomingHitLimit);
    private const int IncomingHitLimit = 6;
    private const float IncomingHitSeconds = 1.4f;
    private const int IncomingInset = 34;

    private void ObserveIncomingHit(Signal signal, bool playerHit)
    {
        // Bearings from the sector being left mean nothing after a jump.
        if (signal.Kind == NoticeKind.Jump) incomingHits.Clear();
        else if (signal.Kind == NoticeKind.Hit && playerHit) RecordIncomingHit(signal);
    }

    private void RecordIncomingHit(Signal signal)
    {
        var ship = campaign.Flagship;
        var shooter = signal.Source is { } id ? campaign.Find(id) : null;
        var toward = shooter is { Alive: true } && shooter.Sector == ship.Sector ? shooter.Position - ship.Position : signal.From - signal.To;
        if (toward.LengthSquared() < 1e-4f || !float.IsFinite(toward.X) || !float.IsFinite(toward.Y)) return;
        var bearing = Numerics.Normalize(toward);
        var heavy = signal.Impact is ImpactOutcome.Hull or ImpactOutcome.ShieldBreak;
        for (var i = 0; i < incomingHits.Count; i++)
        {
            var known = incomingHits[i];
            if (known.Shooter is { } same && same == signal.Source || Numerics.Dot(known.Bearing, bearing) > .94f)
            {
                incomingHits[i] = new(signal.Source ?? known.Shooter, bearing, IncomingHitSeconds, heavy || known.Heavy);
                return;
            }
        }
        if (incomingHits.Count == IncomingHitLimit) incomingHits.RemoveAt(0);
        incomingHits.Add(new(signal.Source, bearing, IncomingHitSeconds, heavy));
    }

    private void UpdateIncomingHits(float dt)
    {
        for (var i = incomingHits.Count - 1; i >= 0; i--)
        {
            var left = incomingHits[i].Left - dt;
            if (left <= 0) incomingHits.RemoveAt(i);
            else incomingHits[i] = incomingHits[i] with { Left = left };
        }
    }

    // Null when the shooter is in view or the flagship is off the flight view.
    private IncomingArc? IncomingArcFor(IncomingHit hit)
    {
        var ship = campaign.Flagship;
        var inner = FlightSafe;
        inner.Inflate(-IncomingInset, -IncomingInset);
        var center = Project(ship.Position);
        if (!inner.Contains(center.ToPoint())) return null;
        var bearing = hit.Bearing;
        if (hit.Shooter is { } id && campaign.Find(id) is { Alive: true } shooter && shooter.Sector == ship.Sector)
        {
            if (FlightSafe.Contains(Project(shooter.Position).ToPoint())) return null;
            var live = shooter.Position - ship.Position;
            if (live.LengthSquared() > 1e-4f) bearing = Numerics.Normalize(live);
        }
        var direction = new Vector2(bearing.X, bearing.Y);
        // Distance along the bearing to the inset edge of the flight view.
        var reach = float.MaxValue;
        if (direction.X > 1e-4f) reach = Math.Min(reach, (inner.Right - center.X) / direction.X);
        if (direction.X < -1e-4f) reach = Math.Min(reach, (inner.Left - center.X) / direction.X);
        if (direction.Y > 1e-4f) reach = Math.Min(reach, (inner.Bottom - center.Y) / direction.Y);
        if (direction.Y < -1e-4f) reach = Math.Min(reach, (inner.Top - center.Y) / direction.Y);
        if (!float.IsFinite(reach) || reach < 40) return null;
        var sweep = Math.Clamp(80f / reach, .1f, .32f);
        return new(center, reach, MathF.Atan2(direction.Y, direction.X), sweep, center + direction * reach);
    }

    private void DrawIncomingHits()
    {
        if (incomingHits.Count == 0 || campaign.Flagship.Docked) return;
        draw.Begin();
        foreach (var hit in incomingHits)
        {
            if (IncomingArcFor(hit) is not { } arc) continue;
            var fade = Math.Clamp(hit.Left / IncomingHitSeconds * 1.6f, 0, 1) * (settings.LowFlash ? .7f : 1f);
            var color = hit.Heavy ? Ink.Red : Ink.Amber;
            draw.Arc(arc.Center, arc.Radius, arc.Angle - arc.Sweep, arc.Sweep * 2, Ink.Alpha(color, (int)(70 * fade)), 11, 18);
            draw.AaArc(arc.Center, arc.Radius, arc.Angle - arc.Sweep, arc.Sweep * 2, Ink.Alpha(color, (int)(235 * fade)), 3.5f, 18);
            // A chevron on the arc points out toward the shooter.
            var outward = Vector2.Normalize(arc.Edge - arc.Center);
            var across = new Vector2(-outward.Y, outward.X);
            var tip = arc.Edge + outward * 12;
            draw.AaLine(arc.Edge - across * 9, tip, Ink.Alpha(color, (int)(235 * fade)), 2.5f);
            draw.AaLine(arc.Edge + across * 9, tip, Ink.Alpha(color, (int)(235 * fade)), 2.5f);
        }
        draw.End();
    }
}
