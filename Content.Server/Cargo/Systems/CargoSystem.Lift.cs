using Content.Server._BlackM.Cargo.Workshop;
using Content.Server.Cargo.Components;
using Content.Shared._BlackM.Cargo;
using Content.Shared._BlackM.Cargo.Workshop;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Robust.Shared.Map;

// Partial class must stay in the CargoSystem namespace.
namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    public readonly record struct LiftExportLot(EntityUid Item, HashSet<EntityUid> Snapshot, double Quoted);

    public (EntityUid Item, EntityUid Invoice) LiftSpawnDelivery(CargoOrderData order, EntityCoordinates at)
    {
        FulfillOrder(order, order.Account, at, "PaperCargoInvoice", out var item, out var invoice);
        if (_station.GetOwningStation(item) is { } station)
        {
            var ev = new WorkshopImportSpawnedEvent(station, item, order.OrderId);
            RaiseLocalEvent(ref ev);
        }
        return (item, invoice);
    }

    public bool LiftCanExport(EntityUid uid, out double price)
    {
        price = 0;
        if (TerminatingOrDeleted(uid) || HasComp<CargoTransitComponent>(uid) ||
            !TryComp<TransformComponent>(uid, out var xform) || xform.Anchored ||
            xform.ParentUid != xform.GridUid)
            return false;
        var quote = new WorkshopExportQuoteEvent();
        RaiseLocalEvent(uid, ref quote);
        Entity<CargoIndustrialShipmentComponent>? shipment = null;
        if (quote.Handled && quote.Price > 0 && TryComp<CargoIndustrialShipmentComponent>(uid, out var manifest))
            shipment = (uid, manifest);
        if (!LiftExportTreeSafe(uid, shipment: shipment))
            return false;
        price = quote.Handled ? quote.Price : _pricing.GetPrice(uid);
        return double.IsFinite(price) && price > 0 && price <= int.MaxValue;
    }

    public EntityUid? LiftFindForbidden(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return null;
        if (_mobQuery.HasComponent(uid) || _blacklistQuery.HasComponent(uid))
            return uid;
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (LiftFindForbidden(child) is { } found)
                return found;
        }
        return null;
    }

    // Recursive blacklist, including nested containers.
    private bool LiftExportTreeSafe(EntityUid uid, bool allowReservation = false,
        Entity<CargoIndustrialShipmentComponent>? shipment = null)
    {
        // Only a validated contract shipment may export its exact manifested goods.
        var manifested = shipment is { } approved &&
                         (approved.Owner == uid || approved.Comp.Contents.ContainsKey(uid));
        if (_mobQuery.HasComponent(uid) || (_blacklistQuery.HasComponent(uid) && !manifested) ||
            (!allowReservation && HasComp<CargoTransitComponent>(uid)))
            return false;
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!LiftExportTreeSafe(child, shipment: shipment))
                return false;
        }
        return true;
    }

    private void LiftCollectTree(EntityUid uid, HashSet<EntityUid> into)
    {
        if (!into.Add(uid))
            return;
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
            LiftCollectTree(child, into);
    }

    // Pays only if contents match the snapshot and never more than the quoted price.
    public int LiftCommitExports(IReadOnlyList<LiftExportLot> lots, EntityUid station, HashSet<EntityUid> sold)
    {
        sold.Clear();
        if (TerminatingOrDeleted(station) || !TryComp<StationBankAccountComponent>(station, out var bank))
            return 0;
        ResetBountyPriceChecks();
        double total = 0;
        var current = new HashSet<EntityUid>();
        foreach (var lot in lots)
        {
            if (sold.Contains(lot.Item) || TerminatingOrDeleted(lot.Item) || _station.GetOwningStation(lot.Item) != station)
                continue;
            var quote = new WorkshopExportQuoteEvent();
            RaiseLocalEvent(lot.Item, ref quote);
            Entity<CargoIndustrialShipmentComponent>? shipment = null;
            if (quote.Handled && quote.Price > 0 && TryComp<CargoIndustrialShipmentComponent>(lot.Item, out var manifest))
                shipment = (lot.Item, manifest);
            if (!LiftExportTreeSafe(lot.Item, true, shipment))
                continue;
            current.Clear();
            LiftCollectTree(lot.Item, current);
            if (!current.SetEquals(lot.Snapshot))
            {
                Log.Warning($"Cargo lift: package {ToPrettyString(lot.Item)} was tampered with during export, sale refused.");
                continue;
            }
            var price = quote.Handled ? quote.Price : _pricing.GetPrice(lot.Item);
            if (!double.IsFinite(price) || price <= 0)
                continue;
            price = Math.Min(price, lot.Quoted);
            if (!double.IsFinite(price) || price <= 0 || price > int.MaxValue || total + price > int.MaxValue)
                continue;
            if (quote.Handled)
            {
                // Approve the payout before the handler consumes contract bookkeeping.
                var commit = new WorkshopExportCommitEvent(station, price);
                RaiseLocalEvent(lot.Item, ref commit);
                if (!commit.Handled || !commit.Accepted || commit.Amount <= 0 || commit.Amount > price)
                    continue;
                price = commit.Amount;
            }
            total += price;
            sold.Add(lot.Item);
        }
        if (sold.Count == 0)
            return 0;
        var ev = new EntitySoldEvent(new HashSet<EntityUid>(sold), station);
        RaiseLocalEvent(ref ev);
        foreach (var uid in sold)
            Del(uid);
        var amount = (int) Math.Round(total);
        UpdateBankAccount((station, bank), amount, bank.PrimaryAccount, false);
        Dirty(station, bank);
        Log.Info($"Cargo lift exported {sold.Count} packages for {amount} at station {station}.");
        return amount;
    }

    public bool LiftCommitExport(EntityUid uid, EntityUid station)
    {
        if (TerminatingOrDeleted(uid))
            return false;
        var snapshot = new HashSet<EntityUid>();
        LiftCollectTree(uid, snapshot);
        var sold = new HashSet<EntityUid>();
        return LiftCommitExports(new[] { new LiftExportLot(uid, snapshot, double.MaxValue) }, station, sold) > 0;
    }

    public void LiftRefund(EntityUid station, CargoOrderData order, int count)
    {
        if (count <= 0 || !TryComp<StationBankAccountComponent>(station, out var bank))
            return;
        UpdateBankAccount((station, bank), order.Price * count, order.Account, false);
        Dirty(station, bank);
        var ev = new WorkshopImportRefundedEvent(station, order.OrderId);
        RaiseLocalEvent(ref ev);
        Log.Info($"Cargo lift refunded {count} units of order {order.OrderId} at station {station}.");
    }
}
