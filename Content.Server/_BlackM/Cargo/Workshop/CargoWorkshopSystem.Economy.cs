using System.Linq;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Shared._BlackM.Cargo;
using Content.Shared._BlackM.Cargo.Workshop;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Examine;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Random;

namespace Content.Server._BlackM.Cargo.Workshop;

public sealed partial class CargoWorkshopSystem
{
    private CargoWorkshopStationComponent EnsureMarket(EntityUid station)
    {
        var data = EnsureComp<CargoWorkshopStationComponent>(station);
        if (data.RefreshAt > _timing.CurTime)
            return data;
        data.RefreshAt = _timing.CurTime + MarketInterval;
        foreach (var commodity in _proto.EnumeratePrototypes<CargoWorkshopCommodityPrototype>())
        {
            if (commodity.PurchasePrice <= 0 || commodity.Product)
                continue;
            data.Prices[commodity.ID] = Math.Max(1, commodity.PurchasePrice * _random.Next(80, 121) / 100);
            data.Stocks[commodity.ID] = Math.Clamp(commodity.Stock, 1, 1000);
        }
        var contracts = _proto.EnumeratePrototypes<CargoWorkshopContractPrototype>()
            .Where(c => c.Quantity > 0 && c.Quantity <= 1000 && c.UnitPrice > 0).ToList();
        _random.Shuffle(contracts);
        data.Offers.Clear();
        var consigned = contracts.FirstOrDefault(c => c.Consigned);
        if (consigned != null)
            data.Offers.Add(consigned.ID);
        data.Offers.AddRange(contracts.Where(c => !c.Consigned).Take(3).Select(c => c.ID));
        AddJournal(data, Loc.GetString("workshop-market-refreshed"));
        return data;
    }

    private void AddJournal(CargoWorkshopStationComponent data, string text)
    {
        data.Journal.Insert(0, $"{(int) _timing.CurTime.TotalMinutes:00}:{_timing.CurTime.Seconds:00}  {text}");
        if (data.Journal.Count > 40)
            data.Journal.RemoveRange(40, data.Journal.Count - 40);
    }

    private bool CanAccept(CargoWorkshopStationComponent data, CargoWorkshopContractPrototype template) =>
        data.Offers.Contains(template.ID) && data.Contracts.Count(c => c.Active) < 3 &&
        !data.Contracts.Any(c => c.Active && c.Template == template.ID) &&
        (!template.Consigned || _timing.CurTime >= data.ConsignmentAvailableAt &&
            !data.Contracts.Any(c => c.Active && c.Consigned));

    private bool QueueSupply(EntityUid console, EntityUid actor, EntityUid station,
        CargoWorkshopStationComponent data, string title, int price, WorkshopPendingDelivery delivery)
    {
        if (data.Pending.Count >= 12 || !TryComp<StationBankAccountComponent>(station, out var bank) ||
            !TryComp<StationCargoOrderDatabaseComponent>(station, out var database) ||
            _cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount) < price)
            return false;
        var id = CargoSystem.GenerateOrderId(database);
        var order = new CargoOrderData(id, "CargoWorkshopSupplyCrate", "ent-CargoWorkshopSupplyCrate", price, 1,
            Name(actor), title, bank.PrimaryAccount, 0) { Approved = true };
        delivery.Name = title;
        delivery.MarketExpiresAt = data.RefreshAt;
        data.Pending[id] = delivery;
        if (_logistics.TryQueueDelivery(station, console, order, out _, out var error) != CargoRoute.Accepted)
        {
            data.Pending.Remove(id);
            _popup.PopupEntity(string.IsNullOrEmpty(error) ? Loc.GetString("workshop-lift-required") : error, console, actor);
            return false;
        }
        _cargo.UpdateBankAccount((station, bank), -price, bank.PrimaryAccount);
        AddJournal(data, Loc.GetString("workshop-order-queued", ("name", title), ("price", price)));
        return true;
    }

    private void Purchase(EntityUid console, EntityUid actor, EntityUid station,
        CargoWorkshopStationComponent data, string id, int quantity)
    {
        if (quantity is < 1 or > CargoWorkshopLimits.MaximumBulkPurchase || !data.Prices.TryGetValue(id, out var price) ||
            !data.Stocks.TryGetValue(id, out var stock) || stock < quantity ||
            !_proto.TryIndex<CargoWorkshopCommodityPrototype>(id, out var prototype) ||
            prototype.Native && quantity > CargoWorkshopLimits.MaximumNativePurchase)
            return;
        var delivery = new WorkshopPendingDelivery { Contents = new() { [id] = quantity } };
        if (QueueSupply(console, actor, station, data, CommodityName(prototype), price * quantity, delivery))
            data.Stocks[id] -= quantity;
    }

    private void AcceptContract(EntityUid console, EntityUid actor, EntityUid station,
        CargoWorkshopStationComponent data, string id)
    {
        if (!_proto.TryIndex<CargoWorkshopContractPrototype>(id, out var template) || !CanAccept(data, template))
            return;
        var contract = new WorkshopContract
        {
            Number = data.NextContract++, Template = id, Product = template.Product.Id,
            Quantity = template.Quantity, UnitPrice = template.UnitPrice, Consigned = template.Consigned,
        };
        if (template.Consigned && !QueueSupply(console, actor, station, data, Loc.GetString(template.Name), 0,
                new WorkshopPendingDelivery { Consignment = contract.Number, Contents = new(template.Supplied) }))
            return;
        data.Contracts.Add(contract);
        AddJournal(data, Loc.GetString("workshop-contract-accepted", ("number", contract.Number), ("name", Loc.GetString(template.Name))));
        data.Contracts.RemoveAll(c => !c.Active && c.Number < data.NextContract - 30);
    }

    private void CancelContract(CargoWorkshopStationComponent data, string id)
    {
        if (!int.TryParse(id, out var number) || data.Contracts.FirstOrDefault(c => c.Number == number && c.Active) is not { } contract)
            return;
        contract.Active = false;
        if (contract.Consigned)
            data.ConsignmentAvailableAt = _timing.CurTime + TimeSpan.FromMinutes(2);
        AddJournal(data, Loc.GetString("workshop-contract-cancelled", ("number", number)));
    }

    private void OnImport(ref WorkshopImportSpawnedEvent args)
    {
        if (!TryComp<CargoWorkshopStationComponent>(args.Station, out var data) ||
            !data.Pending.Remove(args.OrderId, out var delivery))
            return;
        if (!TryComp<EntityStorageComponent>(args.Item, out var storage))
        {
            Log.Error($"Workshop delivery {args.OrderId} has no entity storage.");
            return;
        }
        foreach (var (commodity, amount) in delivery.Contents)
        {
            var prototype = _proto.Index(commodity);
            var coordinates = Transform(args.Item).Coordinates;
            var station = args.Station;
            const int lotSize = 10;
            var items = prototype.Native
                ? Enumerable.Range(0, amount).Select(_ => Spawn(prototype.Entity, coordinates)).ToArray()
                : Enumerable.Range(0, (amount + lotSize - 1) / lotSize)
                    .Select(index => SpawnLot(commodity.Id, Math.Min(lotSize, amount - index * lotSize),
                        delivery.Consignment, station, coordinates)).ToArray();
            foreach (var item in items)
            {
                if (!_containers.Insert(item, storage.Contents))
                    Log.Error($"Workshop delivery {args.OrderId} could not contain {item}.");
            }
        }
        AddJournal(data, Loc.GetString("workshop-order-arrived", ("name", delivery.Name)));
    }

    private int Reserved(EntityUid station, int number)
    {
        var total = 0;
        var query = EntityQueryEnumerator<CargoIndustrialShipmentComponent>();
        while (query.MoveNext(out var uid, out var shipment))
        {
            if (!TerminatingOrDeleted(uid) && !shipment.Committed && shipment.Station == station && shipment.Contract == number)
                total += shipment.Quantity;
        }
        total += _jobs.Values.Where(j => j.Station == station && j.PackingContract == number).Sum(j => j.PackingQuantity);
        return total;
    }

    private void Pack(Entity<CargoWorkshopMachineComponent> ent, EntityUid station, string id, bool automatic = false)
    {
        if (ent.Comp.Kind != WorkshopMachineKind.Packer || _jobs.ContainsKey(ent) || !int.TryParse(id, out var number) ||
            !TryComp<CargoWorkshopStationComponent>(station, out var data) ||
            data.Contracts.FirstOrDefault(c => c.Number == number && c.Active) is not { } contract ||
            Output(ent).ContainedEntities.Count > 0 ||
            automatic && !FreePort(ent, Port(ent, new System.Numerics.Vector2(0, ent.Comp.OutputOffset))))
            return;
        var lots = Input(ent).ContainedEntities.Where(i => TryReadInput(i, out _) && TryComp<CargoIndustrialLotComponent>(i, out var lot) &&
                lot.Station == station && lot.Commodity.Id == contract.Product && lot.Manufactured &&
                lot.Consignment == (contract.Consigned ? number : 0) && _stack.GetCount(i) > 0)
            .ToArray();
        var outstanding = contract.Quantity - contract.Delivered - Reserved(station, number);
        var quantity = Math.Min(outstanding,
            lots.Sum(i => _stack.GetCount(i)));
        if (quantity <= 0 || automatic && quantity < Math.Min(CargoWorkshopLimits.AutomaticShipmentBatch, outstanding))
            return;
        if (automatic)
            quantity = Math.Min(quantity, CargoWorkshopLimits.AutomaticShipmentBatch);
        quantity = Math.Min(quantity, _stack.GetMaxCount(_proto.Index<CargoWorkshopCommodityPrototype>(contract.Product).Entity.Id));
        var selected = new Dictionary<EntityUid, int>();
        var remaining = quantity;
        foreach (var source in lots)
        {
            var take = Math.Min(remaining, _stack.GetCount(source));
            if (take > 0)
                selected[source] = take;
            remaining -= take;
            if (remaining == 0)
                break;
        }
        _jobs[ent] = new WorkshopJob
        {
            Station = station, Consignment = contract.Consigned ? number : 0,
            PackingContract = number, PackingQuantity = quantity, AutomaticPacking = automatic,
            Duration = Math.Max(0.5f, (float) ent.Comp.PackingDuration.TotalSeconds), Inputs = selected,
        };
        SetStatus(ent, "workshop-status-packing");
    }

    private void FinishPacking(Entity<CargoWorkshopMachineComponent> ent, WorkshopJob job)
    {
        if (!TryComp<CargoWorkshopStationComponent>(job.Station, out var data) ||
            data.Contracts.FirstOrDefault(c => c.Number == job.PackingContract && c.Active) is not { } contract ||
            contract.Quantity - contract.Delivered < Reserved(job.Station, job.PackingContract))
        {
            _jobs.Remove(ent);
            SetStatus(ent, "workshop-status-contract-closed");
            return;
        }
        foreach (var (uid, amount) in job.Inputs)
        {
            if (!Input(ent).Contains(uid) || !TryReadInput(uid, out var resource, job.Station) ||
                resource.Count < amount || resource.Commodity.Id != contract.Product || resource.Consignment != job.Consignment ||
                !TryComp<CargoIndustrialLotComponent>(uid, out var lot) || !lot.Manufactured)
            {
                _jobs.Remove(ent);
                SetStatus(ent, "workshop-status-input-changed");
                return;
            }
        }
        if (Output(ent).ContainedEntities.Count > 0)
        {
            SetStatus(ent, "workshop-status-output-full");
            return;
        }
        var quantity = job.PackingQuantity;
        var station = job.Station;
        var number = job.PackingContract;
        var crate = Spawn("CargoWorkshopShipment", Transform(ent).Coordinates);
        var shipment = Comp<CargoIndustrialShipmentComponent>(crate);
        shipment.Station = station;
        shipment.Contract = number;
        shipment.Product = contract.Product;
        shipment.Quantity = quantity;
        var item = SpawnLot(contract.Product, quantity, contract.Consigned ? number : 0, station, Transform(ent).Coordinates, true);
        var contents = _containers.EnsureContainer<Robust.Shared.Containers.Container>(crate, ShipmentId);
        if (!_containers.Insert(item, contents) || !_containers.Insert(crate, Output(ent)))
        {
            Del(item);
            Del(crate);
            return;
        }
        shipment.Contents[item] = quantity;
        foreach (var (source, used) in job.Inputs)
        {
            _stack.Use(source, used);
        }
        _jobs.Remove(ent);
        ent.Comp.Progress = 0;
        SetStatus(ent, "workshop-status-complete");
        _audio.PlayPvs(FinishedSound, ent);
        AddJournal(data, Loc.GetString("workshop-packed", ("number", number), ("amount", quantity)));
    }

    private WorkshopContract? ValidShipment(Entity<CargoIndustrialShipmentComponent> ent)
    {
        var shipment = ent.Comp;
        if (shipment.Committed || shipment.Quantity <= 0 ||
            !TryComp<CargoWorkshopStationComponent>(shipment.Station, out var data) ||
            data.Contracts.FirstOrDefault(c => c.Number == shipment.Contract && c.Active) is not { } contract ||
            contract.Product != shipment.Product || contract.Quantity - contract.Delivered < shipment.Quantity ||
            !_containers.TryGetContainer(ent, ShipmentId, out var container) ||
            shipment.Contents.Count != container.ContainedEntities.Count ||
            shipment.Contents.Values.Sum() != shipment.Quantity)
            return null;
        foreach (var (uid, amount) in shipment.Contents)
        {
            if (!container.Contains(uid) || !TryComp<CargoIndustrialLotComponent>(uid, out var lot) ||
                !lot.Manufactured || _stack.GetCount(uid) != amount || lot.Commodity.Id != contract.Product ||
                lot.Station != shipment.Station || lot.Consignment != (contract.Consigned ? contract.Number : 0))
                return null;
        }
        return contract;
    }

    private void OnExportQuote(Entity<CargoIndustrialShipmentComponent> ent, ref WorkshopExportQuoteEvent args)
    {
        args.Handled = true;
        args.Price = ValidShipment(ent) is { } contract ? (double) ent.Comp.Quantity * contract.UnitPrice : 0;
    }

    private void OnExportCommit(Entity<CargoIndustrialShipmentComponent> ent, ref WorkshopExportCommitEvent args)
    {
        args.Handled = true;
        if (args.Station != ent.Comp.Station || ValidShipment(ent) is not { } contract)
            return;
        var price = (long) ent.Comp.Quantity * contract.UnitPrice;
        if (price <= 0 || price > int.MaxValue || price > args.MaximumPrice)
            return;
        ent.Comp.Committed = true;
        contract.Delivered += ent.Comp.Quantity;
        args.Amount = (int) price;
        args.Accepted = true;
        var data = Comp<CargoWorkshopStationComponent>(args.Station);
        AddJournal(data, Loc.GetString("workshop-shipped", ("number", contract.Number), ("amount", ent.Comp.Quantity), ("price", price)));
        if (contract.Delivered < contract.Quantity)
            return;
        contract.Active = false;
        data.Completed[contract.Product] = data.Completed.GetValueOrDefault(contract.Product) + 1;
        if (contract.Consigned)
            data.ConsignmentAvailableAt = _timing.CurTime + TimeSpan.FromMinutes(2);
        AddJournal(data, Loc.GetString("workshop-contract-complete", ("number", contract.Number)));
    }

    private void OnShipmentExamined(Entity<CargoIndustrialShipmentComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("workshop-shipment-label", ("number", ent.Comp.Contract), ("amount", ent.Comp.Quantity)));
    }

    private void OnShipmentVerbs(Entity<CargoIndustrialShipmentComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Committed ||
            HasComp<CargoTransitComponent>(ent) || HasComp<CargoSealedComponent>(ent))
            return;
        var uid = ent.Owner;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("workshop-unpack"),
            Act = () =>
            {
                if (TerminatingOrDeleted(uid) || HasComp<CargoTransitComponent>(uid) || HasComp<CargoSealedComponent>(uid) ||
                    !_containers.TryGetContainer(uid, ShipmentId, out _))
                    return;
                DropContents(uid, ShipmentId);
                QueueDel(uid);
            },
        });
    }
}
