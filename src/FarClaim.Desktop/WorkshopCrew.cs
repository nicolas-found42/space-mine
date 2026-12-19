using FarClaim.Core;

namespace FarClaim.Desktop;

internal sealed partial class FarClaimGame
{
    private int squadIndex;
    private PaintYard? paletteOrder;

    private void DrawCrewPlan()
    {
        var plan = Draft.CrewPlan;
        Label("CREW SETTINGS   /   SAVED WITH THIS DESIGN", 62, 358, Ink.Amber);
        var fuelName = plan.Fuel switch
        {
            FuelPolicy.FollowHelm => "FOLLOW HELM", FuelPolicy.TopOff => "TOP OFF", _ => plan.Fuel.ToString().ToUpperInvariant()
        };
        Button(new(62, 389, 240, 39), $"FUEL · {fuelName}", () =>
            Draft = Draft with { CrewPlan = plan with { Fuel = NextEnum(plan.Fuel) } });
        Label(plan.Fuel == FuelPolicy.FollowHelm ? "Use the flagship's fuel rule. The flagship defaults to 10." :
            $"Buy or draw a fuel cell at {campaign.RefuelAt(mockup)} hops left or fewer.", 323, 400);
        Button(new(62, 440, 240, 39), $"RETURN · {plan.Dispatch.ToString().ToUpperInvariant()}", () =>
            Draft = Draft with { CrewPlan = plan with { Dispatch = NextEnum(plan.Dispatch) } });
        Label($"Mining crews return at {Campaign.DispatchAt(mockup)} t of {mockup.Capacity} t aboard.", 323, 452);
        draw.Rect(62, 497, 900, 1, Ink.Line);
        Label("FUTURE REINFORCEMENTS   /   SAVES A COPY FOR THE SQUADRON", 62, 515, Ink.Amber);
        var squads = campaign.State.Squadrons?.Where(s => s.TargetHulls.ContainsKey(mockup.Hull)).ToArray() ?? [];
        if (squads.Length == 0)
        {
            var home = campaign.At(selectedSector).Port;
            var owned = home?.Owner == Banner.Freehold && home.Has(Facility.Shipyard);
            Button(new(62, 548, 348, 40), "CREATE WING · 2 HULLS", () =>
                Apply(new CreateSquadron($"Wing {(campaign.State.Squadrons?.Count ?? 0) + 1}", selectedSector,
                    new Order(Duty.Standby, selectedSector, selectedSector), mockup.Hull, 2)), owned,
                disabledReason: owned ? null : "SELECT AN OWNED SHIPYARD TO START A WING");
            Label(owned ? "Standby only. Use F6 to reinforce." : "Select an owned yard to start a wing.", 428, 562);
        }
        else
        {
            var squad = squads[squadIndex % squads.Length];
            Button(new(694, 502, 270, 36), $"WING CREST · {squad.Crest.ToString().ToUpperInvariant()}", () =>
                Apply(new SetCrest(squad.Id, NextEnum(squad.Crest))));
            var hasDesign = squad.Replacements?.ContainsKey(mockup.Hull) == true;
            Button(new(62, 548, 348, 40), squad.Name, () => squadIndex = (squadIndex + 1) % squads.Length, squads.Length > 1,
                disabledReason: "ONLY ONE WING");
            var replacementBlocker = campaign.WorkshopBlocker(mockup.Hull, Draft);
            Button(new(425, 548, 255, 40), "USE DRAFT", () => Apply(new SetReplacement(squad.Id, mockup.Hull, Draft)),
                replacementBlocker == null, disabledReason: replacementBlocker);
            Button(new(694, 548, 270, 40), hasDesign ? "RESTORE FACTORY" : "FACTORY DEFAULT", () => Apply(new SetReplacement(squad.Id, mockup.Hull, null)), hasDesign,
                disabledReason: "THIS WING ALREADY USES THE FACTORY DESIGN");
        }
        draw.Rect(62, 605, 900, 1, Ink.Line);
        Label("YARD PALETTE   /   PAINT ONLY · KEEPS GEAR AND BODYWORK", 62, 623, Ink.Amber);
        var fleet = OwnedFleet().Where(s => s.Sector == selectedSector && campaign.CanServiceAtYard(s)).Select(s => s.Id).ToArray();
        if (paletteOrder is { } pending && (pending.Yard != selectedSector ||
            pending.Colors != Draft.Paintwork || !pending.Ships.SequenceEqual(fleet))) paletteOrder = null;
        var confirmPaint = paletteOrder != null;
        Button(new(62, 654, 290, 40), confirmPaint ? $"CONFIRM · {fleet.Length} SHIPS" : "COPY COLORS TO YARD", () =>
        {
            if (paletteOrder is { } order)
            {
                Apply(order);
                paletteOrder = null;
            }
            else paletteOrder = new(selectedSector, Draft.Paintwork, fleet);
        }, fleet.Length > 0, confirmPaint, disabledReason: "NO SERVICEABLE SHIPS AT THIS YARD");
        if (confirmPaint) Button(new(365, 654, 123, 40), "CANCEL", () => paletteOrder = null);
        Label("Replaces the last undo on repainted ships.", 507, 666);
    }
}
