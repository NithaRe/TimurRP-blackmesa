using System.Linq;
using System.Numerics;
using Content.Shared._BlackM.Cargo;
using Content.Shared._BlackM.Cargo.Workshop;
using Content.Shared.Conveyor;
using Content.Server.Power.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server._BlackM.Cargo.Workshop;

public sealed partial class CargoWorkshopSystem
{
    private void UpdateMachinePower(Entity<CargoWorkshopMachineComponent> ent)
    {
        if (!TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            return;
        // Keep the requested work load through a brownout; changing it on Powered would cause feedback.
        var working = _jobs.TryGetValue(ent, out var job)
            ? (ent.Comp.Enabled || job.PackingContract != 0 && !job.AutomaticPacking) && job.Elapsed < job.Duration
            : ent.Comp.Enabled && ent.Comp.Kind is WorkshopMachineKind.Sorter or WorkshopMachineKind.Buffer &&
              Input(ent).ContainedEntities.Count > 0;
        var load = working ? Math.Max(ent.Comp.IdlePower, ent.Comp.WorkingPower) : ent.Comp.IdlePower;
        if (receiver.Load != load)
            receiver.Load = Math.Max(0, load);
    }

    private EntityCoordinates Port(EntityUid machine, Vector2 offset)
    {
        var transform = Transform(machine);
        return new EntityCoordinates(transform.ParentUid,
            transform.LocalPosition + transform.LocalRotation.RotateVec(offset));
    }

    private bool TryGetFeeder(Entity<CargoWorkshopMachineComponent> ent, out EntityUid feeder)
    {
        feeder = default;
        var beltPosition = Port(ent, new Vector2(0, -1));
        var towardsMachine = _transform.GetWorldRotation(ent.Owner).RotateVec(Vector2.UnitY);
        foreach (var uid in _lookup.GetEntitiesInRange(beltPosition, 0.1f))
        {
            var transform = Transform(uid);
            if (transform.ParentUid != beltPosition.EntityId || !transform.Anchored ||
                Vector2.DistanceSquared(transform.LocalPosition, beltPosition.Position) > 0.0025f ||
                !TryComp<ConveyorComponent>(uid, out var belt) || !belt.Powered || belt.Speed <= 0 ||
                belt.State == ConveyorState.Off)
                continue;
            var rotation = _transform.GetWorldRotation(uid) + belt.Angle;
            if (belt.State == ConveyorState.Reverse)
                rotation += MathF.PI;
            if (Vector2.Dot(rotation.ToWorldVec(), towardsMachine) < 0.99f)
                continue;
            feeder = uid;
            return true;
        }
        return false;
    }

    private bool TouchesFeeder(EntityUid item, EntityUid feeder)
    {
        if (!TryComp<FixturesComponent>(item, out var fixtures))
            return false;
        var contacts = _physics.GetContacts((item, fixtures));
        while (contacts.MoveNext(out var contact))
        {
            if (contact.IsTouching && contact.OtherEnt(item) == feeder)
                return true;
        }
        return false;
    }

    private bool FreePort(EntityUid machine, EntityCoordinates coordinates)
    {
        foreach (var other in _lookup.GetEntitiesInRange(coordinates, 0.35f))
        {
            if (other == machine || TerminatingOrDeleted(other) || Transform(other).ParentUid != coordinates.EntityId)
                continue;
            if (HasComp<CargoIndustrialLotComponent>(other) || HasComp<CargoIndustrialShipmentComponent>(other) ||
                TryComp<PhysicsComponent>(other, out var body) && body.CanCollide && body.Hard)
                return false;
        }
        return true;
    }

    private void UpdateMachine(Entity<CargoWorkshopMachineComponent> ent, float elapsed)
    {
        if (!Usable(ent))
        {
            SetStatus(ent, "workshop-status-no-power");
            return;
        }
        if (ent.Comp.Enabled && ent.Comp.Automatic)
        {
            var input = Port(ent, new Vector2(0, -ent.Comp.InputOffset));
            if (TryGetFeeder(ent, out var feeder))
            {
                foreach (var item in _lookup.GetEntitiesInRange(input, 0.18f))
                {
                    if (Transform(item).ParentUid != input.EntityId || Transform(item).Anchored ||
                        item == ent.Owner || !TouchesFeeder(item, feeder))
                        continue;
                    if (TryInsert(ent, item))
                        break;
                }
            }
            FlushOne(ent);
        }
        if (ent.Comp.Kind is WorkshopMachineKind.Sorter or WorkshopMachineKind.Buffer)
        {
            RouteOne(ent);
            return;
        }
        if (_jobs.TryGetValue(ent, out var job))
        {
            if (!ent.Comp.Enabled && (job.PackingContract == 0 || job.AutomaticPacking))
            {
                SetStatus(ent, "workshop-status-idle");
                return;
            }
            job.Elapsed = Math.Min(job.Duration, job.Elapsed + elapsed);
            ent.Comp.Progress = job.Duration <= 0 ? 1f : job.Elapsed / job.Duration;
            if (job.Elapsed < job.Duration)
                SetStatus(ent, "workshop-status-working");
            else if (job.PackingContract != 0)
                FinishPacking(ent, job);
            else
                FinishJob(ent, job);
            return;
        }
        ent.Comp.Progress = 0;
        if (ent.Comp.Kind == WorkshopMachineKind.Packer)
        {
            if (ent.Comp.Enabled && _station.GetOwningStation(ent.Owner) is { } station &&
                TryComp<CargoWorkshopStationComponent>(station, out var data))
            {
                foreach (var contract in data.Contracts.Where(c => c.Active).OrderBy(c => c.Number))
                    Pack(ent, station, contract.Number.ToString(), automatic: true);
            }
            var status = !ent.Comp.Enabled ? "workshop-status-idle"
                : _jobs.ContainsKey(ent) ? "workshop-status-packing"
                : Output(ent).ContainedEntities.Count > 0 || !FreePort(ent, Port(ent, new Vector2(0, ent.Comp.OutputOffset)))
                    ? "workshop-status-output-full" : "workshop-status-missing-input";
            SetStatus(ent, status);
            return;
        }
        if (!ent.Comp.Enabled)
        {
            SetStatus(ent, "workshop-status-idle");
            return;
        }
        if (ent.Comp.Automatic)
            TryStart(ent);
    }

    private bool AcceptsRecipe(CargoWorkshopMachineComponent machine, CargoWorkshopRecipePrototype recipe) =>
        machine.Kind == recipe.Machine;

    private bool TryStart(Entity<CargoWorkshopMachineComponent> ent)
    {
        if (_jobs.ContainsKey(ent) || !Usable(ent) || ent.Comp.Recipe == null ||
            !_proto.TryIndex<CargoWorkshopRecipePrototype>(ent.Comp.Recipe, out var recipe) ||
            !AcceptsRecipe(ent.Comp, recipe) || recipe.Inputs.Count == 0 || recipe.Outputs.Count == 0 ||
            recipe.Inputs.Any(p => p.Value <= 0 || p.Value > 1000) ||
            recipe.Outputs.Any(p => p.Value <= 0 || p.Value > 1000) ||
            _station.GetOwningStation(ent.Owner) is not { } station)
        {
            SetStatus(ent, "workshop-status-select-recipe");
            return false;
        }
        var input = Input(ent);
        var lots = new List<WorkshopInput>();
        foreach (var uid in input.ContainedEntities)
        {
            if (TryReadInput(uid, out var resource, station))
                lots.Add(resource);
        }
        foreach (var owner in lots.Select(i => i.Consignment).Distinct().Order())
        {
            if (owner != 0 && (recipe.OwnedOnly || !ValidConsignment(station, owner)))
                continue;
            var selected = new Dictionary<EntityUid, int>();
            foreach (var (resource, required) in recipe.Inputs)
            {
                var remaining = required;
                foreach (var candidate in lots.Where(i => i.Consignment == owner && i.Commodity == resource))
                {
                    var take = Math.Min(remaining, candidate.Count);
                    if (take > 0)
                        selected[candidate.Uid] = take;
                    remaining -= take;
                    if (remaining == 0)
                        break;
                }
                if (remaining > 0)
                {
                    selected.Clear();
                    break;
                }
            }
            if (selected.Count == 0)
                continue;
            _jobs[ent] = new WorkshopJob
            {
                Recipe = recipe.ID,
                Station = station,
                Consignment = owner,
                Duration = Math.Max(0.5f, (float) recipe.Duration.TotalSeconds),
                Inputs = selected,
            };
            SetStatus(ent, "workshop-status-working");
            return true;
        }
        SetStatus(ent, "workshop-status-missing-input");
        return false;
    }

    private void FinishJob(Entity<CargoWorkshopMachineComponent> ent, WorkshopJob job)
    {
        if (!_proto.TryIndex<CargoWorkshopRecipePrototype>(job.Recipe, out var recipe))
        {
            _jobs.Remove(ent);
            SetStatus(ent, "workshop-status-invalid-recipe");
            return;
        }
        var input = Input(ent);
        var totals = new Dictionary<Robust.Shared.Prototypes.ProtoId<CargoWorkshopCommodityPrototype>, int>();
        foreach (var (item, used) in job.Inputs)
        {
            if (!input.Contains(item) || !TryReadInput(item, out var resource, job.Station) ||
                resource.Count < used || resource.Consignment != job.Consignment)
            {
                _jobs.Remove(ent);
                SetStatus(ent, "workshop-status-input-changed");
                return;
            }
            totals[resource.Commodity] = totals.GetValueOrDefault(resource.Commodity) + used;
        }
        if (totals.Count != recipe.Inputs.Count || recipe.Inputs.Any(p => totals.GetValueOrDefault(p.Key) != p.Value))
        {
            _jobs.Remove(ent);
            SetStatus(ent, "workshop-status-input-changed");
            return;
        }
        if (job.Consignment != 0 && (!ValidConsignment(job.Station, job.Consignment) || recipe.OwnedOnly))
        {
            _jobs.Remove(ent);
            SetStatus(ent, "workshop-status-contract-closed");
            return;
        }
        var output = Output(ent);
        var count = recipe.Outputs.Sum(p => _proto.Index(p.Key).Native ? p.Value : 1);
        if (output.ContainedEntities.Count + count > Math.Clamp(ent.Comp.OutputCapacity, 1, 16))
        {
            SetStatus(ent, "workshop-status-output-full");
            return;
        }
        var created = new List<EntityUid>();
        try
        {
            foreach (var (commodity, amount) in recipe.Outputs)
            {
                var prototype = _proto.Index(commodity);
                if (prototype.Native && job.Consignment != 0)
                    throw new InvalidOperationException("Consigned input cannot produce unbound materials.");
                var entities = prototype.Native
                    ? Enumerable.Range(0, amount).Select(_ => Spawn(prototype.Entity, Transform(ent).Coordinates)).ToArray()
                    : new[] { SpawnLot(commodity.Id, amount, job.Consignment, job.Station, Transform(ent).Coordinates, true) };
                created.AddRange(entities);
                foreach (var item in entities)
                {
                    if (!_containers.Insert(item, output))
                        throw new InvalidOperationException("Workshop output container refused a product.");
                }
            }
        }
        catch (Exception exception)
        {
            foreach (var item in created)
                Del(item);
            _jobs.Remove(ent);
            SetStatus(ent, "workshop-status-invalid-recipe");
            Log.Error($"Workshop production failed at {ToPrettyString(ent)}: {exception}");
            return;
        }
        // Inputs are consumed only after all physical outputs have been created successfully.
        foreach (var (item, used) in job.Inputs)
        {
            _stack.Use(item, used);
        }
        _jobs.Remove(ent);
        ent.Comp.Progress = 0;
        _audio.PlayPvs(FinishedSound, ent);
        SetStatus(ent, "workshop-status-complete");
    }

    private EntityUid SpawnLot(string commodity, int amount, int consignment, EntityUid station,
        EntityCoordinates coordinates, bool manufactured = false)
    {
        var prototype = _proto.Index<CargoWorkshopCommodityPrototype>(commodity);
        if (amount < 1 || amount > _stack.GetMaxCount(prototype.Entity.Id))
            throw new ArgumentOutOfRangeException(nameof(amount));
        var item = Spawn(prototype.Entity, coordinates);
        var lot = Comp<CargoIndustrialLotComponent>(item);
        lot.Commodity = prototype.ID;
        lot.Consignment = consignment;
        lot.Station = station;
        lot.Manufactured = manufactured && prototype.Product;
        _stack.SetCount(item, amount);
        Dirty(item, lot);
        return item;
    }

    private void FlushOne(Entity<CargoWorkshopMachineComponent> ent)
    {
        var output = Output(ent);
        var item = output.ContainedEntities.FirstOrDefault();
        if (item == EntityUid.Invalid)
            return;
        var coordinates = Port(ent, new Vector2(0, ent.Comp.OutputOffset));
        if (!FreePort(ent, coordinates))
            return;
        if (_containers.Remove(item, output))
        {
            _transform.SetCoordinates(item, coordinates);
            _transform.AttachToGridOrMap(item);
            _stack.TryMergeToContacts(item);
        }
    }

    private void RouteOne(Entity<CargoWorkshopMachineComponent> ent)
    {
        if (!ent.Comp.Enabled)
        {
            SetStatus(ent, "workshop-status-idle");
            return;
        }
        var input = Input(ent);
        var item = input.ContainedEntities.FirstOrDefault();
        if (item == EntityUid.Invalid)
        {
            SetStatus(ent, "workshop-status-missing-input");
            return;
        }
        var side = ent.Comp.Kind == WorkshopMachineKind.Sorter &&
                   TryReadInput(item, out var resource) && resource.Commodity.Id == ent.Comp.Filter;
        var at = Port(ent, side ? new Vector2(ent.Comp.OutputOffset, 0) : new Vector2(0, ent.Comp.OutputOffset));
        if (!FreePort(ent, at))
        {
            SetStatus(ent, "workshop-status-output-full");
            return;
        }
        if (_containers.Remove(item, input))
        {
            _transform.SetCoordinates(item, at);
            _transform.AttachToGridOrMap(item);
        }
        SetStatus(ent, "workshop-status-working");
    }

    private void Eject(Entity<CargoWorkshopMachineComponent> ent, bool output)
    {
        if (!output && _jobs.ContainsKey(ent))
            return;
        var container = output ? Output(ent) : Input(ent);
        var item = container.ContainedEntities.FirstOrDefault();
        if (item == EntityUid.Invalid)
            return;
        var at = Port(ent, new Vector2(output ? -0.8f : 0.8f, 0));
        if (!FreePort(ent, at) || !_containers.Remove(item, container))
            return;
        _transform.SetCoordinates(item, at);
        _transform.AttachToGridOrMap(item);
        _stack.TryMergeToContacts(item);
    }
}
