namespace FarClaim.Core;

public sealed record SwapParts(ShipId First, ShipId Second, Slot Slot) : Command;
public readonly record struct PartExchange(Fitting First, Fitting Second, string? Blocker);

public sealed partial class Campaign
{
    public PartExchange PreviewSwap(SwapParts request)
    {
        if (!Enum.IsDefined(request.Slot) || request.First == request.Second ||
            Find(request.First) is not { Alive: true, Banner: Banner.Freehold } first ||
            Find(request.Second) is not { Alive: true, Banner: Banner.Freehold } second ||
            first.Sector != second.Sector || !CanServiceAtYard(first) || !CanServiceAtYard(second))
            return new(default, default, "Bring both ships to the same yard.");
        var slot = request.Slot;
        var left = first.Fit.At(slot);
        var right = second.Fit.At(slot);
        if (left == right) return new(first.Fit, second.Fit, "Same part in both sockets.");
        var a = right is { } r ? first.Fit.With(slot, r) : first.Fit.WithoutPlant();
        var b = left is { } l ? second.Fit.With(slot, l) : second.Fit.WithoutPlant();
        string? Check(Ship ship, Fitting fit)
        {
            var issue = DesignBlocker(ship.Hull, fit);
            if (issue != null) return $"FC-{ship.Id.Value:000} · {issue}";
            if (ship.Cargo.Total > Catalog.CargoCapacity(ship.Hull, fit))
                return $"Unload FC-{ship.Id.Value:000} before swapping.";
            return null;
        }
        return new(a, b, Check(first, a) ?? Check(second, b));
    }

    private ActionResult ExchangeParts(SwapParts request)
    {
        var offer = PreviewSwap(request);
        if (offer.Blocker is { } reason) return ActionResult.Reject(reason);
        var first = Find(request.First)!;
        var second = Find(request.Second)!;
        var slot = (int)request.Slot;
        var wearA = GetModuleWear(first, request.Slot);
        var wearB = GetModuleWear(second, request.Slot);
        void Refit(Ship ship, Fitting fit, float wear)
        {
            ship.Fit = fit;
            ship.Shield = Math.Min(ship.Shield, ship.MaximumShield);
            ship.OverheatMask = (byte)(ship.OverheatMask & ~(1 << slot));
            if (wear > 0 || ship.ModuleWear != null)
                (ship.ModuleWear ??= new float[Catalog.Slots.Length])[slot] = wear;
            // One-sided undo would duplicate the part now on the other hull.
            State.RefitUndo?.RemoveAll(entry => entry.Ship == ship.Id);
        }
        Refit(first, offer.First, wearB);
        Refit(second, offer.Second, wearA);
        State.Progress.Refit += 2;
        return ActionResult.Accept($"Exchanged {request.Slot} parts · {first.Name} / {second.Name} · no charge.");
    }
}
