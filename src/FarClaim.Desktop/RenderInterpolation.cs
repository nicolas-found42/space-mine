using FarClaim.Core;
using Microsoft.Xna.Framework;
using Numerics = System.Numerics.Vector2;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    // The simulation steps at a fixed 60 Hz, but frames arrive at the display's rate. Ships and shots are
    // drawn between their last two steps, by the fraction of a step that real time has run past the last
    // one. The poses are written into the live objects only for the flight draw and restored bit-for-bit
    // afterwards, so the simulation never sees them. Probes draw raw poses unless a probe opts in.
    private readonly record struct ShipPose(Numerics Position, float Heading, Numerics Velocity = default, float Radius = 20,
        Ship? Body = null);
    private readonly Dictionary<ShipId, ShipPose> poseBefore = [];
    private readonly Dictionary<ShipId, ShipPose> poseAfter = [];
    private readonly List<(Ship Ship, ShipPose Pose)> restoreShips = [];
    private readonly List<(Projectile Shot, Numerics Position)> restoreShots = [];
    private bool interpolateRender;
    private long poseTick = -1;
    private float RenderAlpha => (float)flightClock.Alpha;

    private bool InterpolationLive => interpolateRender && poseTick == campaign.State.Tick && RenderAlpha < 1;

    private void RecordPoses(Dictionary<ShipId, ShipPose> poses)
    {
        // Recorded even without interpolation: a ship lost this step is gone before its breakup is drawn.
        poses.Clear();
        var sector = campaign.Flagship.Sector;
        foreach (var ship in campaign.State.Ships)
            if (ship.Sector == sector) poses[ship.Id] = new(ship.Position, ship.Heading, ship.Velocity, Campaign.ShipRadius(ship), ship);
        if (ReferenceEquals(poses, poseAfter)) poseTick = campaign.State.Tick;
    }

    // Interpolated flagship position for the camera, so the view tracks the hull that is drawn.
    private Numerics RenderPosition(Ship ship) =>
        InterpolationLive && Interpolate(ship) is { } pose ? pose.Position : ship.Position;

    private ShipPose? Interpolate(Ship ship)
    {
        // A pose that changed outside a step (jump, restore, probe edit) is drawn as it is.
        if (!poseBefore.TryGetValue(ship.Id, out var before) || !poseAfter.TryGetValue(ship.Id, out var after) ||
            after.Position != ship.Position || after.Heading != ship.Heading)
            return null;
        // A step that moved the hull much further than its velocity explains was a jump or a reset, not flight.
        var expected = ship.Velocity * Campaign.StepTime;
        if (Numerics.Distance(after.Position - before.Position, expected) > 4 + expected.Length() * .5f) return null;
        var turn = MathHelper.WrapAngle(after.Heading - before.Heading);
        return new(Numerics.Lerp(before.Position, after.Position, RenderAlpha), MathHelper.WrapAngle(before.Heading + turn * RenderAlpha));
    }

    private void BeginRenderPoses()
    {
        restoreShips.Clear();
        restoreShots.Clear();
        if (!InterpolationLive) return;
        var sector = campaign.Flagship.Sector;
        foreach (var ship in campaign.State.Ships)
        {
            if (ship.Sector != sector || Interpolate(ship) is not { } pose) continue;
            restoreShips.Add((ship, new(ship.Position, ship.Heading)));
            ship.Position = pose.Position;
            ship.Heading = pose.Heading;
        }
        // Shots fly straight between steps, so their previous position is one step back along the velocity.
        var lag = (1 - RenderAlpha) * Campaign.StepTime;
        foreach (var shot in campaign.State.Shots)
        {
            restoreShots.Add((shot, shot.Position));
            shot.Position -= shot.Velocity * lag;
        }
    }

    private void EndRenderPoses()
    {
        foreach (var (ship, pose) in restoreShips)
        {
            ship.Position = pose.Position;
            ship.Heading = pose.Heading;
        }
        foreach (var (shot, position) in restoreShots) shot.Position = position;
        restoreShips.Clear();
        restoreShots.Clear();
    }
}
