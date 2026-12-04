using System.Linq;
using Content.Shared._BlackM.Cargo.Workshop;
using Content.Shared.Cargo.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;

namespace Content.Server._BlackM.Cargo.Workshop;

public sealed partial class CargoWorkshopSystem
{
    private string CommodityName(CargoWorkshopCommodityPrototype prototype) => _proto.Index(prototype.Entity).Name;

    private WorkshopItemEntry ItemEntry(string id, int amount = 0, int required = 0, int consignment = 0)
    {
        var prototype = _proto.Index<CargoWorkshopCommodityPrototype>(id);
        return new WorkshopItemEntry
        {
            Id = id, ProtoId = prototype.Entity.Id, Name = CommodityName(prototype),
            Amount = amount, Required = required, Consignment = consignment,
        };
    }

    private void OnTerminalOpened(Entity<CargoWorkshopTerminalComponent> ent, ref BoundUIOpenedEvent args) => UpdateTerminalUi(ent);
    private void OnMachineOpened(Entity<CargoWorkshopMachineComponent> ent, ref BoundUIOpenedEvent args) => UpdateMachineUi(ent);

    private void OnTerminalRequest(Entity<CargoWorkshopTerminalComponent> ent, ref WorkshopRequestMessage args)
    {
        if (!Allowed(ent, args.Actor) || args.Id.Length > 128 ||
            _station.GetOwningStation(ent.Owner) is not { } station)
            return;
        var data = EnsureMarket(station);
        switch (args.Command)
        {
            case WorkshopCommand.Purchase:
                Purchase(ent, args.Actor, station, data, args.Id, args.Amount);
                break;
            case WorkshopCommand.AcceptContract:
                AcceptContract(ent, args.Actor, station, data, args.Id);
                break;
            case WorkshopCommand.CancelContract:
                CancelContract(data, args.Id);
                break;
        }
        UpdateTerminalUi(ent);
    }

    private void OnMachineRequest(Entity<CargoWorkshopMachineComponent> ent, ref WorkshopRequestMessage args)
    {
        if (!Allowed(ent, args.Actor) || args.Id.Length > 128 ||
            _station.GetOwningStation(ent.Owner) is not { } station)
            return;
        switch (args.Command)
        {
            case WorkshopCommand.SelectRecipe:
                if (!_jobs.ContainsKey(ent) && _proto.TryIndex<CargoWorkshopRecipePrototype>(args.Id, out var recipe) &&
                    AcceptsRecipe(ent.Comp, recipe))
                    ent.Comp.Recipe = args.Id;
                break;
            case WorkshopCommand.Toggle:
                ent.Comp.Enabled = !ent.Comp.Enabled;
                break;
            case WorkshopCommand.CancelJob:
                _jobs.Remove(ent);
                ent.Comp.Enabled = false;
                ent.Comp.Progress = 0;
                SetStatus(ent, "workshop-status-idle");
                break;
            case WorkshopCommand.EjectInput:
                Eject(ent, false);
                break;
            case WorkshopCommand.EjectOutput:
                Eject(ent, true);
                break;
            case WorkshopCommand.Pack:
                Pack(ent, station, args.Id);
                break;
            case WorkshopCommand.SetFilter:
                if (ent.Comp.Kind == WorkshopMachineKind.Sorter &&
                    (args.Id == "" || _proto.HasIndex<CargoWorkshopCommodityPrototype>(args.Id)))
                    ent.Comp.Filter = args.Id;
                break;
        }
        UpdateMachineUi(ent);
    }

    private WorkshopContractEntry ContractEntry(EntityUid station, WorkshopContract contract)
    {
        var product = _proto.Index<CargoWorkshopCommodityPrototype>(contract.Product);
        return new WorkshopContractEntry
        {
            Number = contract.Number, Id = contract.Template,
            Name = _proto.TryIndex<CargoWorkshopContractPrototype>(contract.Template, out var template)
                ? Loc.GetString(template.Name) : contract.Template,
            ProductProtoId = product.Entity.Id, ProductName = CommodityName(product),
            Requested = contract.Quantity, Delivered = contract.Delivered, Reserved = Reserved(station, contract.Number),
            UnitPrice = contract.UnitPrice, Consigned = contract.Consigned, Active = contract.Active,
        };
    }

    private void UpdateTerminalUi(Entity<CargoWorkshopTerminalComponent> ent)
    {
        if (_station.GetOwningStation(ent.Owner) is not { } station)
            return;
        var data = EnsureMarket(station);
        var state = new WorkshopTerminalState
        {
            RefreshSeconds = Math.Max(0, (int) (data.RefreshAt - _timing.CurTime).TotalSeconds),
            Deliveries = data.Pending.OrderBy(p => p.Key)
                .Select(p => Loc.GetString("workshop-pending", ("number", p.Key), ("name", p.Value.Name))).ToList(),
        };
        if (TryComp<StationBankAccountComponent>(station, out var bank))
            state.Balance = _cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount);
        foreach (var (id, price) in data.Prices
                     .OrderBy(p => _proto.Index<CargoWorkshopCommodityPrototype>(p.Key).Native)
                     .ThenBy(p => CommodityName(_proto.Index<CargoWorkshopCommodityPrototype>(p.Key))))
        {
            var prototype = _proto.Index<CargoWorkshopCommodityPrototype>(id);
            var supply = new WorkshopSupplyEntry
            {
                Id = id, ProtoId = prototype.Entity.Id, Name = CommodityName(prototype),
                Price = price, Stock = data.Stocks.GetValueOrDefault(id),
                MaximumOrder = prototype.Native ? CargoWorkshopLimits.MaximumNativePurchase : CargoWorkshopLimits.MaximumBulkPurchase,
            };
            var breakdown = _proto.EnumeratePrototypes<CargoWorkshopRecipePrototype>()
                .FirstOrDefault(r => r.Machine == WorkshopMachineKind.Disassembler && r.Inputs.Count == 1 && r.Inputs.ContainsKey(id));
            if (breakdown != null)
                supply.Yield = breakdown.Outputs.Select(p => ItemEntry(p.Key.Id, p.Value)).ToList();
            state.Supplies.Add(supply);
        }
        foreach (var contract in data.Contracts.Where(c => c.Active).OrderBy(c => c.Number))
            state.Contracts.Add(ContractEntry(station, contract));
        foreach (var id in data.Offers)
        {
            var template = _proto.Index<CargoWorkshopContractPrototype>(id);
            var product = _proto.Index(template.Product);
            state.Contracts.Add(new WorkshopContractEntry
            {
                Id = id, Name = Loc.GetString(template.Name), ProductProtoId = product.Entity.Id,
                ProductName = CommodityName(product), Requested = template.Quantity, UnitPrice = template.UnitPrice,
                Consigned = template.Consigned, CanAccept = CanAccept(data, template),
            });
        }
        var machines = EntityQueryEnumerator<CargoWorkshopMachineComponent>();
        while (machines.MoveNext(out var uid, out var machine))
        {
            if (_station.GetOwningStation(uid) != station)
                continue;
            state.Machines.Add(new WorkshopMachineEntry
            {
                Entity = GetNetEntity(uid), Name = Name(uid), Status = Loc.GetString(machine.Status), Progress = machine.Progress,
                Recipe = machine.Recipe != null && _proto.TryIndex<CargoWorkshopRecipePrototype>(machine.Recipe, out var recipe)
                    ? Loc.GetString(recipe.Name) : "",
                InputCount = Input(uid).ContainedEntities.Count, OutputCount = Output(uid).ContainedEntities.Count,
            });
        }
        _ui.SetUiState(ent.Owner, WorkshopUiKey.Terminal, state);
    }

    private List<WorkshopItemEntry> ContainerEntries(Container container)
    {
        var items = new List<WorkshopItemEntry>();
        foreach (var uid in container.ContainedEntities)
        {
            if (TryReadInput(uid, out var resource))
                items.Add(ItemEntry(resource.Commodity.Id, resource.Count, consignment: resource.Consignment));
            else
                items.Add(new WorkshopItemEntry { Name = Name(uid), ProtoId = MetaData(uid).EntityPrototype?.ID ?? "", Amount = _stack.GetCount(uid) });
        }
        return items;
    }

    private void UpdateMachineUi(Entity<CargoWorkshopMachineComponent> ent)
    {
        var station = _station.GetOwningStation(ent.Owner);
        var state = new WorkshopMachineState
        {
            Name = Name(ent), Kind = ent.Comp.Kind, Powered = Usable(ent), Enabled = ent.Comp.Enabled,
            Working = _jobs.ContainsKey(ent), Status = Loc.GetString(ent.Comp.Status),
            RecipeId = ent.Comp.Recipe ?? "", FilterId = ent.Comp.Filter ?? "", Progress = ent.Comp.Progress,
            InputCapacity = Math.Clamp(ent.Comp.InputCapacity, 1, 32), OutputCapacity = Math.Clamp(ent.Comp.OutputCapacity, 1, 16),
            Inputs = ContainerEntries(Input(ent)), Outputs = ContainerEntries(Output(ent)),
        };
        foreach (var commodity in _proto.EnumeratePrototypes<CargoWorkshopCommodityPrototype>().Where(c => !c.Native || c.InputStack != null).OrderBy(c => c.ID))
            state.Commodities.Add(ItemEntry(commodity.ID));
        foreach (var recipe in _proto.EnumeratePrototypes<CargoWorkshopRecipePrototype>().Where(r => AcceptsRecipe(ent.Comp, r)).OrderBy(r => r.ID))
        {
            var groups = state.Inputs.GroupBy(i => i.Consignment)
                .Where(g => (g.Key == 0 || station is { } owner && ValidConsignment(owner, g.Key)) &&
                            (!recipe.OwnedOnly || g.Key == 0)).ToArray();
            var available = groups.Any(g => recipe.Inputs.All(p => g.Where(i => i.Id == p.Key.Id).Sum(i => i.Amount) >= p.Value));
            var best = groups.FirstOrDefault(g => recipe.Inputs.All(p => g.Where(i => i.Id == p.Key.Id).Sum(i => i.Amount) >= p.Value))
                       ?? groups.FirstOrDefault();
            state.Recipes.Add(new WorkshopRecipeEntry
            {
                Id = recipe.ID, Name = Loc.GetString(recipe.Name), Machine = Loc.GetString($"workshop-kind-{recipe.Machine.ToString().ToLowerInvariant()}"),
                Seconds = (float) recipe.Duration.TotalSeconds,
                Available = available,
                Inputs = recipe.Inputs.Select(p => ItemEntry(p.Key.Id, best?.Where(i => i.Id == p.Key.Id).Sum(i => i.Amount) ?? 0, p.Value)).ToList(),
                Outputs = recipe.Outputs.Select(p => ItemEntry(p.Key.Id, p.Value)).ToList(),
            });
        }
        if (station is { } owningStation && TryComp<CargoWorkshopStationComponent>(owningStation, out var data))
            state.Contracts = data.Contracts.Where(c => c.Active).Select(c => ContractEntry(owningStation, c)).ToList();
        _ui.SetUiState(ent.Owner, WorkshopUiKey.Machine, state);
    }
}
