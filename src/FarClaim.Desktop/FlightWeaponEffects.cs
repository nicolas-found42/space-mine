using FarClaim.Core;
using Microsoft.Xna.Framework;

namespace FarClaim.Desktop;

internal sealed partial class FlightEffects
{
    private const int MuzzleLimit = 40;
    private const int HitLimit = 24;
    private const float DischargeSeconds = .115f;

    private readonly record struct Discharge(ShipId? Mount, bool Auxiliary, Vector2 Mouth, Vector2 Direction,
        Color Tint, float Left, bool Soft);

    private readonly record struct HitMark(Vector2 Center, Vector2 Contact, float Radius, float Angle, Color Tint,
        ImpactOutcome Impact, float Left, float Duration, bool Player, bool Soft);

    private readonly List<Discharge> discharges = new(MuzzleLimit);
    private readonly List<HitMark> hits = new(HitLimit);

    // Only resolved ship gun shots can move a barrel. Port and point-defense events use their world-space source.
    private void ReceiveShot(Signal signal, Vector2 from, Color tint, bool reduced)
    {
        var direction = signal.Direction();
        if (direction.LengthSquared() == 0) return;
        var axis = new Vector2(direction.X, direction.Y);
        var mount = signal.Emitter.HasValue ? signal.Source : null;
        var next = new Discharge(mount, signal.Auxiliary, from, axis, ToolColor(signal.Emitter, tint), DischargeSeconds, reduced);
        if (mount.HasValue)
        {
            for (var i = discharges.Count - 1; i >= 0; i--)
            {
                var previous = discharges[i];
                if (previous.Mount != mount || previous.Auxiliary != signal.Auxiliary) continue;
                // A scatter volley sends one event per pellet. Its first and last aim bound the visible barrel axis.
                if (signal.Emitter == Module.Scattergun && previous.Left == DischargeSeconds)
                {
                    var sum = previous.Direction + axis;
                    next = next with { Direction = sum.LengthSquared() > .001f ? sum : axis, Mouth = previous.Mouth };
                }
                discharges[i] = next;
                return;
            }
        }
        if (discharges.Count == MuzzleLimit)
        {
            var oldest = 0;
            for (var i = 1; i < discharges.Count; i++)
                if (discharges[i].Left < discharges[oldest].Left) oldest = i;
            discharges.RemoveAt(oldest);
        }
        discharges.Add(next);
    }

    public bool TryWeaponCue(ShipId ship, bool auxiliary, out Vector2 direction, out float strength)
    {
        foreach (var discharge in discharges)
        {
            if (discharge.Mount != ship || discharge.Auxiliary != auxiliary) continue;
            direction = Vector2.Normalize(discharge.Direction);
            strength = discharge.Left / DischargeSeconds;
            return true;
        }
        direction = Vector2.Zero;
        strength = 0;
        return false;
    }

    private void ReceiveHit(ImpactOutcome outcome, Vector2 from, Vector2 center, Color tint, Color material,
        bool reduced, bool player)
    {
        var normal = from - center;
        var angle = normal.LengthSquared() > .001f ? MathF.Atan2(normal.Y, normal.X) : -.75f;
        if (outcome == ImpactOutcome.None)
        {
            Burst(from, material, reduced ? 1 : 4, 57, .22f, 2.8f, NoticeKind.Hit, normal, Hemisphere);
            return;
        }

        var color = outcome switch
        {
            ImpactOutcome.Shield or ImpactOutcome.ShieldBreak => Ink.Cyan,
            ImpactOutcome.Scrape => Ink.Mix(Ink.Amber, Ink.Text, .30f),
            _ => Ink.Mix(Ink.Amber, tint, .22f)
        };
        switch (outcome)
        {
            case ImpactOutcome.Hull:
                Burst(from, color, reduced ? 2 : 8, 132, .29f, 3.5f, NoticeKind.Hit, normal, 1.48f);
                break;
            case ImpactOutcome.Scrape:
                var tangent = new Vector2(-normal.Y, normal.X);
                Burst(from, color, reduced ? 1 : 4, 60, .18f, 2.7f, NoticeKind.Hit, tangent, 1.1f);
                break;
        }

        // Preserve space for damage to the pilot when a fleet is exchanging fire.
        if (hits.Count >= HitLimit - (player ? 0 : 5))
        {
            if (!player) return;
            var other = hits.FindIndex(hit => !hit.Player);
            hits.RemoveAt(other >= 0 ? other : 0);
        }
        var duration = outcome switch
        {
            ImpactOutcome.ShieldBreak => .31f,
            ImpactOutcome.Shield => .23f,
            ImpactOutcome.Hull => .24f,
            _ => .17f
        };
        hits.Add(new(center, from, MathF.Max(7, normal.Length()), angle, color, outcome, duration, duration, player, reduced));
    }

    private void UpdateWeaponEffects(float dt)
    {
        for (var i = discharges.Count - 1; i >= 0; i--)
        {
            var mark = discharges[i];
            var left = mark.Left - dt;
            if (left <= 0) discharges.RemoveAt(i);
            else discharges[i] = mark with { Left = left };
        }
        for (var i = hits.Count - 1; i >= 0; i--)
        {
            var mark = hits[i];
            var left = mark.Left - dt;
            if (left <= 0) hits.RemoveAt(i);
            else hits[i] = mark with { Left = left };
        }
    }

    private void DrawWeaponEffects(Drawing draw, Matrix projection, Rectangle safe, bool sparse)
    {
        var zoom = projection.M11;
        foreach (var discharge in discharges)
        {
            if (discharge.Mount.HasValue) continue; // drawn at the physical hardware by the ship assembly
            var reveal = RevealProjected(discharge.Mouth, projection, safe, 13, zoom);
            if (reveal <= 0f) continue;
            var axis = Vector2.Normalize(discharge.Direction);
            var side = new Vector2(-axis.Y, axis.X);
            var fade = discharge.Left / DischargeSeconds;
            var tint = Ink.Alpha(discharge.Tint, (int)((discharge.Soft ? 135 : 192) * reveal * fade));
            var mouth = discharge.Mouth;
            draw.Line(mouth - side * 2.7f, mouth + side * 2.7f, tint, 1.6f);
            draw.Line(mouth, mouth + axis * 7, tint, 1.25f);
        }
        foreach (var mark in hits)
        {
            if (sparse && !mark.Player) continue;
            var fade = mark.Left / mark.Duration;
            var age = mark.Soft ? 0f : 1f - fade;
            var arc = mark.Impact is ImpactOutcome.Shield or ImpactOutcome.ShieldBreak;
            var origin = arc ? mark.Center : mark.Contact;
            var extent = arc ? mark.Radius + 12 : 20;
            var reveal = RevealProjected(origin, projection, safe, extent, zoom);
            if (reveal <= 0f) continue;
            var color = Ink.Alpha(mark.Tint, (int)((mark.Soft ? 165 : 218) * reveal * fade));

            if (arc)
            {
                DrawShieldImpact(draw, mark, color, age);
                continue;
            }
            var outwards = new Vector2(MathF.Cos(mark.Angle), MathF.Sin(mark.Angle));
            var across = new Vector2(-outwards.Y, outwards.X);
            var contact = mark.Contact;
            if (mark.Impact == ImpactOutcome.Scrape)
            {
                draw.AaLine(contact - across * 6, contact + across * 6, color, 1.5f);
                continue;
            }
            var tip = contact + outwards * (8 + age * 5);
            draw.AaLine(contact - outwards * 2, tip, color, 2.7f);
            draw.Line(contact, contact + outwards * 5 + across * 4, Ink.Fade(color, .66f), 1.5f);
            draw.Line(contact, contact + outwards * 5 - across * 4, Ink.Fade(color, .66f), 1.5f);
        }
    }

    private static void DrawShieldImpact(Drawing draw, HitMark mark, Color color, float age)
    {
        var breaking = mark.Impact == ImpactOutcome.ShieldBreak;
        var radius = mark.Radius + 2.4f + age * 4.2f;
        if (breaking)
        {
            // Two separated shield fragments leave a gap at the point of collapse.
            var gap = .17f + age * .48f;
            draw.AaArc(mark.Center, radius, mark.Angle - 1.3f, 1.3f - gap, color, 2.8f, 9);
            draw.AaArc(mark.Center, radius, mark.Angle + gap, 1.3f - gap, color, 2.8f, 9);
            draw.Arc(mark.Center, radius + 5, mark.Angle - .85f, 1.7f, Ink.Fade(color, .48f), 1.4f, 12);
            return;
        }
        var half = .51f + age * .24f;
        draw.AaArc(mark.Center, radius, mark.Angle - half, half * 2, color, 2.6f, 10);
        if (!mark.Soft)
            draw.Arc(mark.Center, radius + 4, mark.Angle - half * .75f, half * 1.5f, Ink.Fade(color, .47f), 1.2f, 8);
    }
}
