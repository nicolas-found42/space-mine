using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private bool ghostDoctrine;

    private void DrawGhostFit(Ship ship)
    {
        var hull = mockup.Hull;
        var same = ship.Hull == hull;
        var preview = same ? campaign.SimulateFit(ship.Id, Draft)
            : campaign.SimulateHullFit(hull, Draft, selectedSector);
        var before = preview.CurrentProfile;
        var after = preview.ProposedProfile;
        draw.Head(ghostDoctrine ? "Tactical doctrine" : "Ghost fitting", 62, 353, 31, Ink.Text);
        Button(new(731, 350, 234, 39), ghostDoctrine ? "SHOW FIT COMPARISON" : "TACTICAL DOCTRINE",
            () => ghostDoctrine = !ghostDoctrine);
        if (ghostDoctrine)
        {
            DrawGhostDoctrine(ship);
            return;
        }

        Label("PERFORMANCE", 62, 409, Ink.Amber);
        draw.Right(same ? "INSTALLED" : "FACTORY", 627, 409, 15, Ink.Amber);
        draw.Right("DRAFT", 787, 409, 15, Ink.Amber);
        draw.Right("CHANGE", 963, 409, 15, Ink.Amber);
        var y = 441;
        void Row(string metric, float a, float b)
        {
            Label(metric, 62, y);
            draw.Right($"{a:0.0}", 627, y, 15, Ink.Dim);
            draw.Right($"{b:0.0}", 787, y, 15, Ink.Text);
            draw.Right($"{b - a:+0.0;-0.0;0.0}", 963, y, 15, Math.Abs(b - a) > .05f ? Ink.Amber : Ink.Dim);
            y += 27;
        }
        Row("POWER MARGIN", before.PowerCapacity - before.PowerDraw, after.PowerCapacity - after.PowerDraw);
        Row("SUSTAINED THERMAL MARGIN", before.SustainedHeatMargin, after.SustainedHeatMargin);
        Row("WET MASS (T)", before.WetMass, after.WetMass);
        Row("ACCELERATION", before.EffectiveAcceleration, after.EffectiveAcceleration);
        Row("SHIELDS", before.EffectiveShields, after.EffectiveShields);
        Row("CARGO CAPACITY (T)", before.CargoCapacity, after.CargoCapacity);
        Row("CUTTER OUTPUT", before.ExtractionRate, after.ExtractionRate);
        Row("ESTIMATED WEAPON OUTPUT", before.WeaponBurstDps, after.WeaponBurstDps);
        var quote = same ? $"{preview.ChangedSlots} changes · refit {PriceLabel(preview.NetCost)}"
            : $"Construction {Campaign.DesignPrice(hull, Draft):N0} cr";
        DrawTrimmed(preview.Blocker is { } issue ? $"{quote} · {issue}" : quote,
            62, 673, 690, 15, preview.Blocker is null ? Ink.Mint : Ink.Amber);
        Button(new(759, 659, 206, 40), "ISOLATED TRIAL", () => ShowBench(Bench.Trial));
    }

    private void DrawGhostDoctrine(Ship ship)
    {
        string Words<T>(T value) where T : Enum => string.Concat(value.ToString().Select((c, i) =>
            i > 0 && char.IsUpper(c) ? $" {char.ToUpperInvariant(c)}" : char.ToUpperInvariant(c).ToString()));
        void Set(TargetingDoctrine doctrine, FleetRole role, DroneMode drones) =>
            Apply(new SetShipDoctrine(ship.Id, doctrine, role, drones));
        Label($"ACTIVE ORDERS FOR FC-{ship.Id.Value:000} / {ship.Name}", 62, 410, Ink.Amber);
        Label("TARGETING", 62, 462);
        Button(new(225, 448, 300, 39), Words(ship.Doctrine), () => Set(NextEnum(ship.Doctrine), ship.Role, ship.Drones));
        Label("SUPPORT ROLE", 62, 517);
        Button(new(225, 503, 300, 39), Words(ship.Role), () => Set(ship.Doctrine, NextEnum(ship.Role), ship.Drones));
        Label("DRONE MISSION", 62, 572);
        Button(new(225, 558, 300, 39), Words(ship.Drones), () => Set(ship.Doctrine, ship.Role, NextEnum(ship.Drones)));
        DrawTrimmed(ship.Role switch
        {
            FleetRole.EwarWebber => "Webber slows nearby hostile ships.",
            FleetRole.EwarJammer => "Jammer reduces nearby hostile accuracy.",
            FleetRole.RepairTender => "Repair tender restores nearby friendly hulls and shields.",
            FleetRole.DroneCarrier => "Carrier operates the selected drone mission with its wing.",
            _ => "Standard flight role uses no specialist support system."
        }, 62, 635, 900, 15, Ink.Text);
        Label("These orders apply directly to the selected ship.", 62, 673, Ink.Amber);
    }
}
