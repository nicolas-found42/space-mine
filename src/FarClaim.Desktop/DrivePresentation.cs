using FarClaim.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private readonly record struct DrivePorts(Vector2 RearPort, Vector2 RearStarboard,
        Vector2 InnerPort, Vector2 InnerStarboard, Vector2 BowPort, Vector2 BowStarboard,
        Vector2 Port, Vector2 Starboard);

    private readonly Dictionary<(Banner, Hull), DrivePorts> stockDrivePorts = [];
    private Texture2D? drivePlume;

    private DrivePorts DrivePortsFor(Ship ship)
    {
        const float pitch = .151f;
        var layout = ship.Fit.Frame.Layout;
        if (layout.Custom)
        {
            // The keel always supplies the opposing fore and aft banks. Lateral nozzles
            // follow the outer face of a panel when that side extends beyond the keel.
            Vector2 SidePort(int side)
            {
                var row = side < 0 ? 0 : 2;
                for (var step = 0; step < HullLayout.Width; step++)
                {
                    var column = step == 0 ? 2 : step % 2 == 1 ? 2 - (step + 1) / 2 : 2 + step / 2;
                    if (layout.Occupied(row * HullLayout.Width + column))
                        return new((column - 2) * pitch, side * pitch * 1.46f);
                }
                return new(0f, side * pitch * .46f);
            }

            const float aft = -pitch * 1.455f;
            const float bow = pitch * 1.455f;
            var throat = ship.Fit.Paintwork.Engines == Nozzles.Cluster ? .044f : pitch * .17f;
            return new(new(aft, -throat), new(aft, throat), new(aft, -.014f), new(aft, .014f),
                new(bow, -.043f), new(bow, .043f), SidePort(-1), SidePort(1));
        }

        var key = (ship.Banner, ship.Hull);
        var sections = ship.Fit.Frame.Sections;
        if (sections == default && stockDrivePorts.TryGetValue(key, out var ports)) return ports;
        var rim = art.HullRim(art.Model(ship));
        Vector2 Axial(float y, bool positive) => new(rim.DriveEdge(y, alongHull: true, positive: positive), y);
        Vector2 Lateral(float x, bool positive) => new(x, rim.DriveEdge(x, alongHull: false, positive: positive));
        var assembly = ShipAssembly.Resolve(ship.Hull, sections);
        var port = assembly.Exhaust(-1);
        var starboard = assembly.Exhaust(1);
        ports = new(port, starboard, Axial(-.05f, false), Axial(.05f, false),
            Axial(port.Y, true), Axial(starboard.Y, true),
            Lateral(-.075f, false), Lateral(-.075f, true));
        if (sections == default) stockDrivePorts.Add(key, ports);
        return ports;
    }

    private void DrawDriveHardware(Ship ship, Vector2 center, Vector2 forward, float size)
    {
        var ports = DrivePortsFor(ship);
        var across = new Vector2(-forward.Y, forward.X);
        var paint = ship.Fit.Paintwork;
        var material = Ink.Mix(Ink.Text, Procedural.Pigment(paint.Trim, Ink.Dim), .22f);
        var nozzle = art.FittingPlate(MountPart.Nozzle);
        var heading = MathF.Atan2(forward.Y, forward.X);
        void Fit(Vector2 position, Vector2 axis, float angle, float length, float width)
        {
            var mouth = center + (forward * position.X + across * position.Y) * size;
            draw.Sprite(nozzle, mouth - axis * (size * length * .33f), length * size, width * size, angle, material);
        }

        if (paint.Engines != Nozzles.Stock)
        {
            var compact = ship.Fit.Frame.Layout.Custom;
            var bell = paint.Engines == Nozzles.Twin ? (compact ? .049f : .074f) : (compact ? .035f : .059f);
            Fit(ports.RearPort, -forward, heading + MathF.PI, .13f, bell);
            Fit(ports.RearStarboard, -forward, heading + MathF.PI, .13f, bell);
            if (paint.Engines == Nozzles.Cluster)
            {
                Fit(ports.InnerPort, -forward, heading + MathF.PI, .09f, .027f);
                Fit(ports.InnerStarboard, -forward, heading + MathF.PI, .09f, .027f);
            }
        }

        Fit(ports.BowPort, forward, heading, .073f, .045f);
        Fit(ports.BowStarboard, forward, heading, .073f, .045f);
        Fit(ports.Port, -across, heading - MathHelper.PiOver2, .078f, .055f);
        Fit(ports.Starboard, across, heading + MathHelper.PiOver2, .078f, .055f);
    }

    private void DrawDrive(Ship ship, Vector2 center, Vector2 forward, float size, Color tint, bool player)
    {
        var output = player ? presentedDrive : ship.DriveOutput;
        if (output.Thrust <= .025f && output.Reverse <= .025f && Math.Abs(output.Strafe) <= .025f &&
            output.Brake <= .08f && !output.Boosting) return;

        var across = new Vector2(-forward.Y, forward.X);
        var ports = DrivePortsFor(ship);
        var restrained = settings.LowFlash || settings.FieldLegibility;
        var engineColor = Ink.Mix(tint, new Color(208, 229, 242), .36f);
        var steeringColor = Ink.Mix(Cyan, Ink.Text, .20f);
        var brakeColor = Ink.Mix(Ink.Red, Ink.Amber, .53f);
        var velocity = X(ship.Velocity);
        var brake = output.Brake > .08f && velocity.LengthSquared() > .001f
            ? Vector2.Normalize(velocity) * output.Brake
            : Vector2.Zero;
        var brakeForward = Vector2.Dot(brake, forward);
        var brakeAcross = Vector2.Dot(brake, across);

        void Jet(Vector2 socket, Vector2 axis, float angle, float power, Color color, float length, float width)
        {
            if (power <= .025f) return;
            var mouth = center + (forward * socket.X + across * socket.Y) * size;
            DrawDrivePlume(mouth, axis, angle, length * size, width * size, power, color, restrained);
        }

        // An eased release is residual light in the bell. Coasting itself never produces a jet.
        var thrust = output.Boosting ? MathF.Max(output.Thrust, .78f) : output.Thrust;
        if (ship.DriveOutput.Thrust <= .025f && !output.Boosting) thrust *= .27f;
        var rearBrake = MathF.Max(0f, -brakeForward);
        var (burnLength, burnWidth) = ship.Banner switch
        {
            Banner.Meridian => (.57f, .142f),
            Banner.Cinder => (.74f, .106f),
            Banner.Vesper => (.70f, .097f),
            _ => (.66f, .115f)
        };
        var length = output.Boosting ? (reducedMotion ? .70f : .98f) : (reducedMotion ? .39f : burnLength) * thrust + .055f;
        var rearColor = rearBrake > thrust ? brakeColor : engineColor;
        var rearLength = MathF.Max(length, .20f * rearBrake);
        var rearPower = MathF.Max(thrust, rearBrake);
        var exhaustWidth = ship.Fit.Paintwork.Engines == Nozzles.Twin ? burnWidth * 1.26f : burnWidth;
        if (ship.Fit.Frame.Layout.Custom) exhaustWidth *= .57f;
        var rearAngle = ship.Heading + MathF.PI;
        Jet(ports.RearPort, -forward, rearAngle, rearPower, rearColor, rearLength, exhaustWidth);
        Jet(ports.RearStarboard, -forward, rearAngle, rearPower, rearColor, rearLength, exhaustWidth);
        if (ship.Fit.Paintwork.Engines == Nozzles.Cluster)
        {
            Jet(ports.InnerPort, -forward, rearAngle, thrust, engineColor, length * .70f, exhaustWidth * .50f);
            Jet(ports.InnerStarboard, -forward, rearAngle, thrust, engineColor, length * .70f, exhaustWidth * .50f);
        }
        if (output.Boosting && !player) hostileBoostPresented = true;

        var bowPower = MathF.Max(output.Reverse, brakeForward);
        var bowColor = brakeForward > output.Reverse ? brakeColor : steeringColor;
        Jet(ports.BowPort, forward, ship.Heading, bowPower, bowColor, .055f + .24f * bowPower, .098f);
        Jet(ports.BowStarboard, forward, ship.Heading, bowPower, bowColor, .055f + .24f * bowPower, .098f);
        var portPower = MathF.Max(output.Strafe, -brakeAcross);
        var starboardPower = MathF.Max(-output.Strafe, brakeAcross);
        Jet(ports.Port, -across, ship.Heading - MathHelper.PiOver2, portPower,
            -brakeAcross > output.Strafe ? brakeColor : steeringColor, .05f + .30f * portPower, .088f);
        Jet(ports.Starboard, across, ship.Heading + MathHelper.PiOver2, starboardPower,
            brakeAcross > -output.Strafe ? brakeColor : steeringColor, .05f + .30f * starboardPower, .088f);
    }

    private void DrawDrivePlume(Vector2 mouth, Vector2 axis, float angle, float length, float width,
        float power, Color tint, bool restrained)
    {
        var plume = drivePlume ??= Procedural.Texture(GraphicsDevice, 96, 32, (x, y) =>
        {
            var downwind = (x + .5f) / 96f;
            var across = Math.Abs((y + .5f) / 16f - 1f);
            var envelope = (1f - downwind) * (.63f + 1.75f * downwind);
            var density = Math.Clamp((1f - across / envelope) * 1.30f, 0f, 1f);
            var falloff = 1f - downwind;
            return new Color(255, 255, 255, (int)(255f * density * density * falloff));
        });
        var brightness = MathF.Sqrt(Math.Clamp(power, 0f, 1f));
        var body = Ink.Alpha(tint, (int)((restrained ? 146 : 237) * brightness));
        var core = Ink.Alpha(Ink.Mix(tint, Ink.Text, .54f), (int)((restrained ? 139 : 251) * brightness));
        draw.Sprite(plume, mouth + axis * (length * .50f), length, width, angle, body);
        draw.Sprite(plume, mouth + axis * (length * .19f), length * .38f, width * .53f, angle, core);
    }

    private void DisposeDriveTextures()
    {
        drivePlume?.Dispose();
        workLampCone?.Dispose();
        drivePlume = null;
        workLampCone = null;
    }
}
