using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Systems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Server.Station.Systems;
using Content.Shared._BlackM.Cargo;
using Content.Shared._BlackM.Cargo.Workshop;
using Content.Shared.Access.Systems;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Cargo.Workshop;

public sealed partial class CargoWorkshopSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private CargoSystem _cargo = default!;
    [Dependency] private CargoLogisticsSystem _logistics = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private const string InputId = "workshop-input";
    private const string OutputId = "workshop-output";
    private const string ShipmentId = "workshop-shipment";
    private const float Step = 0.25f;
    private static readonly TimeSpan MarketInterval = TimeSpan.FromMinutes(7);
    private static readonly SoundSpecifier FinishedSound = new SoundPathSpecifier("/Audio/Machines/chime.ogg");
    private readonly Dictionary<EntityUid, WorkshopJob> _jobs = new();
    private readonly Dictionary<EntityUid, TimeSpan> _lastRequest = new();
    private float _scan;
    private float _uiTime;

    private sealed class WorkshopJob
    {
        public string Recipe = "";
        public EntityUid Station;
        public int Consignment;
        public float Elapsed;
        public float Duration;
        public Dictionary<EntityUid, int> Inputs = new();
        public int PackingContract;
        public int PackingQuantity;
        public bool AutomaticPacking;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CargoWorkshopMachineComponent, MapInitEvent>(OnMachineInit);
        SubscribeLocalEvent<CargoWorkshopMachineComponent, ComponentShutdown>(OnMachineShutdown);
        SubscribeLocalEvent<CargoWorkshopMachineComponent, DestructionEventArgs>(OnMachineDestroyed);
        SubscribeLocalEvent<CargoWorkshopMachineComponent, InteractUsingEvent>(OnInsert);
        SubscribeLocalEvent<CargoIndustrialLotComponent, ExaminedEvent>(OnLotExamined);
        SubscribeLocalEvent<CargoIndustrialLotComponent, GetVerbsEvent<AlternativeVerb>>(OnLotVerbs);
        SubscribeLocalEvent<CargoIndustrialShipmentComponent, ExaminedEvent>(OnShipmentExamined);
        SubscribeLocalEvent<CargoIndustrialShipmentComponent, DestructionEventArgs>(OnShipmentDestroyed);
        SubscribeLocalEvent<CargoIndustrialShipmentComponent, GetVerbsEvent<AlternativeVerb>>(OnShipmentVerbs);
        SubscribeLocalEvent<CargoIndustrialShipmentComponent, WorkshopExportQuoteEvent>(OnExportQuote);
        SubscribeLocalEvent<CargoIndustrialShipmentComponent, WorkshopExportCommitEvent>(OnExportCommit);
        SubscribeLocalEvent<WorkshopImportSpawnedEvent>(OnImport);
        SubscribeLocalEvent<WorkshopImportRefundedEvent>(OnImportRefunded);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _jobs.Clear();
            _lastRequest.Clear();
            _scan = _uiTime = 0;
        });
        Subs.BuiEvents<CargoWorkshopMachineComponent>(WorkshopUiKey.Machine, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnMachineOpened);
            subs.Event<WorkshopRequestMessage>(OnMachineRequest);
        });
        Subs.BuiEvents<CargoWorkshopTerminalComponent>(WorkshopUiKey.Terminal, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnTerminalOpened);
            subs.Event<WorkshopRequestMessage>(OnTerminalRequest);
        });
    }

    private void OnMachineInit(Entity<CargoWorkshopMachineComponent> ent, ref MapInitEvent args)
    {
        Input(ent);
        Output(ent);
        UpdateMachinePower(ent);
        _appearance.SetData(ent, WorkshopVisuals.State, ent.Comp.Status);
    }

    private void OnMachineShutdown(Entity<CargoWorkshopMachineComponent> ent, ref ComponentShutdown args)
    {
        _jobs.Remove(ent);
    }

    private void OnMachineDestroyed(EntityUid uid, CargoWorkshopMachineComponent comp, DestructionEventArgs args)
    {
        _jobs.Remove(uid);
        DropContents(uid, InputId, OutputId);
    }

    private void OnShipmentDestroyed(EntityUid uid, CargoIndustrialShipmentComponent comp, DestructionEventArgs args)
    {
        DropContents(uid, ShipmentId);
    }

    private void DropContents(EntityUid uid, params string[] ids)
    {
        var coordinates = Transform(uid).Coordinates;
        foreach (var id in ids)
        {
            if (!_containers.TryGetContainer(uid, id, out var container))
                continue;
            foreach (var item in container.ContainedEntities.ToArray())
            {
                _containers.Remove(item, container, force: true);
                _transform.SetCoordinates(item, coordinates);
                _transform.AttachToGridOrMap(item);
            }
        }
    }

    private Container Input(EntityUid uid) => _containers.EnsureContainer<Container>(uid, InputId);
    private Container Output(EntityUid uid) => _containers.EnsureContainer<Container>(uid, OutputId);

    private bool Usable(EntityUid uid) => Transform(uid).Anchored && this.IsPowered(uid, EntityManager);

    private bool Allowed(EntityUid machine, EntityUid actor)
    {
        if (!Usable(machine) || !_access.IsAllowed(actor, machine))
            return false;
        var now = _timing.CurTime;
        if (_lastRequest.TryGetValue(actor, out var last) && now - last < TimeSpan.FromSeconds(0.1))
            return false;
        _lastRequest[actor] = now;
        return true;
    }

    private void OnInsert(Entity<CargoWorkshopMachineComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryReadInput(args.Used, out _))
            return;
        args.Handled = true;
        if (!Allowed(ent, args.User) || !TryInsert(ent, args.Used))
            _popup.PopupEntity(Loc.GetString("workshop-insert-failed"), ent, args.User);
        UpdateMachineUi(ent);
    }

    private bool TryInsert(Entity<CargoWorkshopMachineComponent> ent, EntityUid item)
    {
        if (!Usable(ent) || HasComp<CargoTransitComponent>(item) || HasComp<CargoSealedComponent>(item) ||
            HasComp<MobStateComponent>(item) || !TryReadInput(item, out var resource) ||
            _station.GetOwningStation(ent.Owner) is not { } station)
            return false;
        var lot = CompOrNull<CargoIndustrialLotComponent>(item);
        if (lot?.Station is { } owner && owner != station)
            return false;
        var input = Input(ent);
        if (input.ContainedEntities.Count >= Math.Clamp(ent.Comp.InputCapacity, 1, 32))
            return false;
        if (resource.Consignment != 0 && !ValidConsignment(station, resource.Consignment))
            return false;
        if (!_containers.Insert(item, input))
            return false;
        if (lot != null)
        {
            lot.Station = station;
            Dirty(item, lot);
        }
        return true;
    }

    private bool ValidConsignment(EntityUid station, int number) =>
        TryComp<CargoWorkshopStationComponent>(station, out var data) &&
        data.Contracts.Any(c => c.Number == number && c.Active && c.Consigned);

    private void OnImportRefunded(ref WorkshopImportRefundedEvent args)
    {
        if (!TryComp<CargoWorkshopStationComponent>(args.Station, out var data) ||
            !data.Pending.Remove(args.OrderId, out var delivery))
            return;
        if (delivery.Consignment != 0)
            CancelContract(data, delivery.Consignment.ToString());
        else if (delivery.MarketExpiresAt == data.RefreshAt)
        {
            foreach (var (commodity, amount) in delivery.Contents)
            {
                if (data.Stocks.TryGetValue(commodity.Id, out var stock))
                    data.Stocks[commodity.Id] = Math.Min(_proto.Index(commodity).Stock, stock + amount);
            }
        }
        AddJournal(data, Loc.GetString("workshop-order-refunded", ("number", args.OrderId)));
    }

    private void SetStatus(Entity<CargoWorkshopMachineComponent> ent, string status)
    {
        if (ent.Comp.Status == status)
            return;
        ent.Comp.Status = status;
        _appearance.SetData(ent, WorkshopVisuals.State, status);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _scan += frameTime;
        _uiTime += frameTime;
        if (_scan < Step)
            return;
        var elapsed = _scan;
        _scan = 0;
        var query = EntityQueryEnumerator<CargoWorkshopMachineComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            UpdateMachinePower((uid, comp));
            UpdateMachine((uid, comp), elapsed);
            UpdateMachinePower((uid, comp));
        }
        if (_uiTime < 1f)
            return;
        _uiTime = 0;
        var terminals = EntityQueryEnumerator<CargoWorkshopTerminalComponent>();
        while (terminals.MoveNext(out var uid, out var comp))
        {
            if (_station.GetOwningStation(uid) is { } station)
                EnsureMarket(station);
            if (_ui.IsUiOpen(uid, WorkshopUiKey.Terminal))
                UpdateTerminalUi((uid, comp));
        }
        query = EntityQueryEnumerator<CargoWorkshopMachineComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_ui.IsUiOpen(uid, WorkshopUiKey.Machine))
                UpdateMachineUi((uid, comp));
        }
        foreach (var actor in _lastRequest.Keys.Where(actor => TerminatingOrDeleted(actor)).ToArray())
            _lastRequest.Remove(actor);
    }

    private void OnLotExamined(Entity<CargoIndustrialLotComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Consignment != 0)
            args.PushMarkup(Loc.GetString("workshop-lot-consigned", ("number", ent.Comp.Consignment)));
    }

    private void OnLotVerbs(Entity<CargoIndustrialLotComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (ent.Comp.Consignment == 0 || !args.CanAccess || !args.CanInteract ||
            HasComp<CargoSealedComponent>(ent) || HasComp<CargoTransitComponent>(ent) || _containers.IsEntityInContainer(ent))
            return;
        var uid = ent.Owner;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("workshop-return-consigned"),
            Act = () =>
            {
                if (!TerminatingOrDeleted(uid) && !HasComp<CargoSealedComponent>(uid) &&
                    !HasComp<CargoTransitComponent>(uid) && !_containers.IsEntityInContainer(uid))
                    QueueDel(uid);
            },
        });
    }
}
