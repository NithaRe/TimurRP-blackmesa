using System.Numerics;
using Content.Server._BlackM.Environment;
using Content.Server.Decals;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._BlackM.Elevator;
using Content.Shared._BlackM.Environment;
using Content.Shared._BlackM.SpeechBarks;
using Content.Shared._BlackM.Vehicles.Components;
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._BlackM.Elevator;

[ByRefEvent]
public record struct BlackMArrivalDriveFinishedEvent;

[RegisterComponent]
public sealed partial class BlackMArrivalDriveStateComponent : Component
{
    [ViewVariables] public EntityUid? Rider;
    [ViewVariables] public EntityUid Station;
    [ViewVariables] public EntityUid? Road;
    [ViewVariables] public int Slot;
    [ViewVariables] public float Duration = 60f;
    [ViewVariables] public TimeSpan Spawned;
    [ViewVariables] public TimeSpan Start;
    [ViewVariables] public bool Started;
    [ViewVariables] public bool IntroFaded;
    [ViewVariables] public bool OutroFaded;
    [ViewVariables] public bool Releasing;
    [ViewVariables] public TimeSpan NextSync;
    [ViewVariables] public int NextBeat;
    public List<BlackMArrivalDriveBeat> Script = new();

    public List<Vector2> Path = new();

    public List<float> Headings = new();

    [ViewVariables] public string JobName = string.Empty;
    [ViewVariables] public EntityUid? GMan;
    [ViewVariables] public EntityUid? GManLamp;
    public TimeSpan? GManLampOn;

    public readonly List<(float Distance, EntityUid Lamp)> DriveLamps = new();

    public readonly List<(EntityUid Lamp, TimeSpan At, bool On)> TremorFlickers = new();

    [ViewVariables] public bool Checkpoint;
    [ViewVariables] public int Phase;
    [ViewVariables] public TimeSpan PhaseStart;
    [ViewVariables] public float BrakeStart;
    [ViewVariables] public float StopDistance;
    [ViewVariables] public bool Approaching;
    public bool StopCalled;
    [ViewVariables] public float LastFakeSpeed;
    public bool FlashlightCalm;
    public readonly List<BlackMArrivalDriveGuard> Guards = new();
    public TimeSpan LastGuardTick;
    public TimeSpan? WaitStarted;
    public List<BlackMArrivalDriveCheckpointStep> Steps = new();
    [ViewVariables] public int NextStep;
    public TimeSpan NextStepAt;
    [ViewVariables] public bool AwaitingAnswer;
    public TimeSpan AnswerDeadline;
    public int AnswerQuestion;
}

public sealed class BlackMArrivalDriveBeat
{
    public float At;
    public string Text = string.Empty;
    public float Jolt;
    public BlackMArrivalDriveBeatKind Kind = BlackMArrivalDriveBeatKind.Say;
    public BlackMArrivalDriveSpeaker Speaker;
    public int Group;

    public float BaseAt;

    public bool Optional;
}

public enum BlackMArrivalDriveSpeaker : byte
{
    Driver,
    Radio,
}

public sealed partial class BlackMElevatorSystem
{
    [Dependency] private NoSpaceSystem _noSpace = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IMapManager _mapManager = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private TileSystem _tileSystem = default!;
    [Dependency] private DecalSystem _decals = default!;

    private const float DriveIntroHold = 2.5f;
    private const float DriveIntroFadeTime = 3.0f;
    private const float DriveOutroFadeTime = 2.6f;
    private const float DriveRideIntensity = 0.35f;
    private const float DriveFadeInAtElevator = 1.8f;
    private const float DriveMinDuration = 20f;
    private const float DriveMaxDuration = 90f;
    private static readonly TimeSpan DriveAttachTimeout = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan DriveSyncPeriod = TimeSpan.FromSeconds(1);

    internal const float DrivePathStep = 0.5f;
    private const float DriveRoadLead = 24f;
    private const float DriveRoadTail = 40f;
    private const float DriveStraightStart = 30f;
    private const float DriveRoadHalf = 2.5f;
    private const float DriveShoulderHalf = 3.6f;
    private const float DriveGroundHalf = 22f;

    private const string DriveStreetlightLit = "BlackMArrivalDriveStreetlight";
    private const string DriveStreetlightBroken = "BlackMDecorStreetlightBroken";
    private const float DriveStreetlightStep = 20f;
    private const float DriveStreetlightBrokenChance = 0.15f;

    private const string DriveTileAsphalt = "FloorAsphalt";
    private const string DriveTileShoulder = "FloorLowDesert";
    private const string DriveTileDesert = "FloorDesert";

    private static readonly (string Proto, float Weight, float MinOffset)[] DriveProps =
    {
        ("BlackMDecorDesertYucca", 3f, 1.5f),
        ("BlackMDecorDesertYuccaBranched", 2.2f, 1.5f),
        ("FloraRockSolid", 1.6f, 2.5f),
        ("BlackMDecorRockLedge", 0.9f, 7f),
        ("BlackMDecorRubbleSmall", 0.6f, 1f),
        ("BlackMDecorTire", 0.25f, 1f),
        ("BlackMDecorBarrelTipped", 0.15f, 2f),
    };

    private static readonly string[] DriveRockDecals =
        { "Rock01", "Rock02", "Rock03", "Rock04", "Rock05", "Rock06", "Rock07" };

    private static readonly string[] DriveGrassDecals =
        { "Grassa1", "Grassa2", "Grassa3", "Grassa4", "Grassa5", "Grassb1", "Grassb2", "Grassb3" };

    private static readonly string[] DriveBushDecals =
        { "Busha1", "Busha2", "Busha3", "Bushb1", "Bushb2", "Bushb3", "Bushc1", "Bushc2" };

    private static readonly Color DriveDryGrass = Color.FromHex("#C9B27C");
    private static readonly Color DriveDryBush = Color.FromHex("#A89466");

    private const float DriveBumpAt = 0.62f;
    private const BlackMArrivalDriveSpeaker Driver = BlackMArrivalDriveSpeaker.Driver;
    private const BlackMArrivalDriveSpeaker Radio = BlackMArrivalDriveSpeaker.Radio;
    private static readonly SoundPathSpecifier DriveRadioBlip = new("/Audio/_BlackM/Radio/receive_1.ogg");

    private static readonly (float At, string Key, int Variants, BlackMArrivalDriveSpeaker[]? Chain, bool Optional)[] DriveBeats =
    {
        (0.06f, "wake", 4, null, false),
        (0.16f, "who", 3, null, false),
        (0.25f, "radio", 4, new[] { Radio, Driver, Radio }, true),
        (0.40f, "lore", 6, null, true),
        (DriveBumpAt, "bump", 3, null, true),
        (0.70f, "story", 4, new[] { Driver, Driver }, true),
        (0.82f, "dispatch", 3, new[] { Radio, Driver }, false),
        (0.92f, "arrive", 3, null, true),
    };

    private const float DriveChainGap = 0.5f;

    private readonly List<EntityUid> _driveFinished = new();

    private void InitializeArrivalDrive()
    {
        SubscribeLocalEvent<BlackMArrivalDriveStateComponent, ContainerIsRemovingAttemptEvent>(OnDriveRemoveAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveStateComponent, EntityTerminatingEvent>(OnDriveTerminating);
        InitializeArrivalDriveEvents();
    }

    private void OnDriveRemoveAttempt(Entity<BlackMArrivalDriveStateComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (!ent.Comp.Releasing)
            args.Cancel();
    }

    private void OnDriveTerminating(Entity<BlackMArrivalDriveStateComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!ent.Comp.Releasing)
            FinishArrivalDrive(ent.Owner, ent.Comp, deleteCar: false);
    }

    private bool TryBeginArrivalDrive(PlayerSpawningEvent ev, EntityUid station, BlackMElevatorStationComponent cfg, ProtoId<JobPrototype> job)
    {
        if (!cfg.ArrivalDrive || !_proto.HasIndex<EntityPrototype>(cfg.ArrivalDriveCar))
            return false;

        var map = EnsureArrivalDriveMap(cfg);
        var mapId = Transform(map).MapID;

        var slot = 0;
        while (cfg.ArrivalDriveSlots.Contains(slot))
            slot++;

        var duration = Math.Clamp(cfg.ArrivalDriveDuration, DriveMinDuration, DriveMaxDuration);
        var dialogueDuration = cfg.ArrivalDriveCheckpoint ? duration - DriveBrakeTime : duration;

        var origin = new Vector2(slot * BlackMArrivalDrive.LaneSpacing, 0f);
        var path = new List<Vector2>();
        var headings = new List<float>();
        BuildDrivePath(origin, duration, path, headings);

        var road = BuildDriveRoad(mapId, path, headings, duration, dialogueDuration);

        _noSpace.Refill(map);

        var startIndex = Math.Min((int) (DriveRoadLead / DrivePathStep), path.Count - 2);
        var startPos = path[startIndex];

        var car = Spawn(cfg.ArrivalDriveCar, new EntityCoordinates(road, startPos));
        if (!TryComp(car, out BMCarComponent? carComp))
        {
            Log.Warning($"Arrival drive car {cfg.ArrivalDriveCar} has no BMCarComponent, skipping cutscene.");
            Del(car);
            QueueDel(road);
            return false;
        }

        var mob = _stationSpawning.SpawnPlayerMob(new EntityCoordinates(road, startPos), job, ev.HumanoidCharacterProfile, station);
        ev.SpawnResult = mob;

        var passengers = _container.EnsureContainer<Container>(car, carComp.PassengerContainerId);
        if (!_container.Insert(mob, passengers))
        {
            Log.Warning($"Failed to seat {ToPrettyString(mob)} into arrival drive car, sending straight to elevator.");
            Del(car);
            QueueDel(road);
            SendToElevator(station, mob);
            return true;
        }

        StripDriveActions(car, carComp, mob);

        EnsureComp<BlackMArrivalDriveRiderComponent>(mob);

        carComp.Engine = BMCarEngineState.Running;
        carComp.Headlights = true;
        Dirty(car, carComp);
        if (_lights.TryGetLight(car, out var headlight))
            _lights.SetEnabled(car, true, headlight);

        var fake = EnsureComp<BlackMArrivalDriveCarComponent>(car);
        fake.FakeSpeed = BlackMArrivalDrive.Speed;
        Dirty(car, fake);

        var barks = EnsureComp<SpeechBarksComponent>(car);
        barks.Data = cfg.ArrivalDriveDriverBark.Clone();
        Dirty(car, barks);

        var state = EnsureComp<BlackMArrivalDriveStateComponent>(car);
        state.Rider = mob;
        state.Station = station;
        state.Road = road;
        state.Slot = slot;
        state.Duration = duration;
        state.Spawned = _timing.CurTime;
        state.Path = path;
        state.Headings = headings;
        state.Script = BuildDriveScript(mob, job, dialogueDuration, cfg.ArrivalDriveCheckpoint);
        SetupArrivalDriveEvents(state, cfg, job);

        PlaceCarOnRoad(car, state, DriveRoadLead);

        cfg.ArrivalDriveSlots.Add(slot);
        return true;
    }

    private EntityUid EnsureArrivalDriveMap(BlackMElevatorStationComponent cfg)
    {
        if (cfg.ArrivalDriveMap is { } existing && !TerminatingOrDeleted(existing))
            return existing;

        var map = _maps.CreateMap(out _);

        var noSpace = EntityManager.ComponentFactory.GetComponent<NoSpaceComponent>();
        noSpace.Gravity = true;
        noSpace.Breathable = true;
        noSpace.FillVacuum = true;
        noSpace.MapLight = cfg.ArrivalDriveLight;
        noSpace.Parallax = cfg.ArrivalDriveParallax;
        AddComp(map, noSpace, true);
        _noSpace.Apply((map, noSpace));

        cfg.ArrivalDriveMap = map;
        cfg.ArrivalDriveSlots.Clear();
        return map;
    }

    private void BuildDrivePath(Vector2 origin, float duration, List<Vector2> path, List<float> headings)
    {
        var length = DriveRoadLead + BlackMArrivalDrive.Speed * duration + DriveRoadTail;
        var count = (int) MathF.Ceiling(length / DrivePathStep) + 2;

        var a1 = _random.NextFloat(0.45f, 0.65f);
        var l1 = _random.NextFloat(130f, 180f);
        var p1 = _random.NextFloat(0f, MathF.Tau);
        var a2 = _random.NextFloat(0.10f, 0.20f);
        var l2 = _random.NextFloat(70f, 100f);
        var p2 = _random.NextFloat(0f, MathF.Tau);

        var pos = origin;
        for (var i = 0; i < count; i++)
        {
            var s = i * DrivePathStep;
            var raw = a1 * MathF.Sin(MathF.Tau * s / l1 + p1) + a2 * MathF.Sin(MathF.Tau * s / l2 + p2);

            var blend = Math.Clamp(s / DriveStraightStart, 0f, 1f);
            blend = blend * blend * (3f - 2f * blend);
            var heading = raw * blend;

            path.Add(pos);
            headings.Add(heading);
            pos += new Vector2(MathF.Sin(heading), MathF.Cos(heading)) * DrivePathStep;
        }
    }

    private EntityUid BuildDriveRoad(MapId mapId, List<Vector2> path, List<float> headings, float duration, float dialogueDuration)
    {
        var grid = _mapManager.CreateGridEntity(mapId);
        var gridUid = grid.Owner;

        var kinds = new Dictionary<Vector2i, byte>();
        var n1 = _random.NextFloat(0f, 100f);
        var n2 = _random.NextFloat(0f, 100f);

        var groundSq = DriveGroundHalf * DriveGroundHalf;
        for (var i = 0; i < path.Count; i += 4)
        {
            var p = path[i];
            var minX = (int) MathF.Floor(p.X - DriveGroundHalf);
            var maxX = (int) MathF.Floor(p.X + DriveGroundHalf);
            var minY = (int) MathF.Floor(p.Y - DriveGroundHalf);
            var maxY = (int) MathF.Floor(p.Y + DriveGroundHalf);

            for (var x = minX; x <= maxX; x++)
            {
                for (var y = minY; y <= maxY; y++)
                {
                    var idx = new Vector2i(x, y);
                    if (kinds.ContainsKey(idx))
                        continue;

                    var c = new Vector2(x + 0.5f, y + 0.5f);
                    if ((c - p).LengthSquared() > groundSq)
                        continue;

                    var noise = MathF.Sin(x * 0.13f + n1) * MathF.Sin(y * 0.11f + n2)
                                + 0.5f * MathF.Sin((x + y) * 0.07f + n1 * 0.5f);
                    kinds[idx] = noise > 0.75f ? (byte) 1 : (byte) 0;
                }
            }
        }

        var roadSq = DriveRoadHalf * DriveRoadHalf;
        var shoulderSq = DriveShoulderHalf * DriveShoulderHalf;
        foreach (var p in path)
        {
            var minX = (int) MathF.Floor(p.X - DriveShoulderHalf);
            var maxX = (int) MathF.Floor(p.X + DriveShoulderHalf);
            var minY = (int) MathF.Floor(p.Y - DriveShoulderHalf);
            var maxY = (int) MathF.Floor(p.Y + DriveShoulderHalf);

            for (var x = minX; x <= maxX; x++)
            {
                for (var y = minY; y <= maxY; y++)
                {
                    var idx = new Vector2i(x, y);
                    var d = (new Vector2(x + 0.5f, y + 0.5f) - p).LengthSquared();
                    kinds.TryGetValue(idx, out var current);

                    if (d <= roadSq)
                        kinds[idx] = 3;
                    else if (d <= shoulderSq && current < 2)
                        kinds[idx] = 2;
                }
            }
        }

        var desert = (ContentTileDefinition) _tileDefs[DriveTileDesert];
        var shoulder = (ContentTileDefinition) _tileDefs[DriveTileShoulder];
        var asphalt = (ContentTileDefinition) _tileDefs[DriveTileAsphalt];

        var tiles = new List<(Vector2i Index, Tile Tile)>(kinds.Count);
        foreach (var (idx, kind) in kinds)
        {
            var def = kind switch
            {
                3 => asphalt,
                2 or 1 => shoulder,
                _ => desert,
            };

            tiles.Add((idx, new Tile(def.TileId, variant: _tileSystem.PickVariant(def))));
        }

        _maps.SetTiles(gridUid, grid.Comp, tiles);

        DecorateDriveRoad(gridUid, path, headings, duration, dialogueDuration);
        return gridUid;
    }

    private void DecorateDriveRoad(EntityUid grid, List<Vector2> path, List<float> headings, float duration, float dialogueDuration)
    {
        var totalWeight = 0f;
        foreach (var prop in DriveProps)
            totalWeight += prop.Weight;

        for (var i = 0; i < path.Count; i += 5)
        {
            foreach (var side in new[] { -1f, 1f })
            {
                if (!_random.Prob(0.5f))
                    continue;

                var roll = _random.NextFloat(0f, totalWeight);
                var pick = DriveProps[0];
                foreach (var prop in DriveProps)
                {
                    roll -= prop.Weight;
                    if (roll <= 0f)
                    {
                        pick = prop;
                        break;
                    }
                }

                var offset = DriveShoulderHalf + _random.NextFloat(pick.MinOffset, 16f);
                var pos = PointBeside(path, headings, i, side * offset, _random.NextFloat(-1f, 1f));
                if (!IsClearOfRoad(path, i, pos, DriveShoulderHalf + 1f))
                    continue;

                Spawn(pick.Proto, new EntityCoordinates(grid, pos));
            }
        }

        for (var i = 0; i < path.Count; i += 2)
        {
            for (var k = 0; k < 2; k++)
            {
                var side = _random.Prob(0.5f) ? -1f : 1f;
                var offset = DriveShoulderHalf + _random.NextFloat(0.3f, DriveGroundHalf - 4f);
                var pos = PointBeside(path, headings, i, side * offset, _random.NextFloat(-1f, 1f));
                if (!IsClearOfRoad(path, i, pos, DriveShoulderHalf))
                    continue;

                var roll = _random.NextFloat();
                string decal;
                Color? color = null;
                if (roll < 0.40f)
                {
                    decal = _random.Pick(DriveRockDecals);
                }
                else if (roll < 0.80f)
                {
                    decal = _random.Pick(DriveGrassDecals);
                    color = DriveDryGrass;
                }
                else
                {
                    decal = _random.Pick(DriveBushDecals);
                    color = DriveDryBush;
                }

                _decals.TryAddDecal(decal, new EntityCoordinates(grid, pos - new Vector2(0.5f, 0.5f)), out _, color,
                    Angle.FromDegrees(_random.Next(0, 4) * 90));
            }
        }

        _driveLitLamps.Clear();

        for (var s = 12f; s < path.Count * DrivePathStep; s += DriveStreetlightStep)
        {
            var i = (int) (s / DrivePathStep);
            var pos = PointBeside(path, headings, i, DriveShoulderHalf + 0.9f, 0f);
            if (!IsClearOfRoad(path, i, pos, DriveRoadHalf + 0.6f))
                continue;

            var lit = !_random.Prob(DriveStreetlightBrokenChance);
            var lamp = Spawn(lit ? DriveStreetlightLit : DriveStreetlightBroken, new EntityCoordinates(grid, pos));
            if (lit)
                _driveLitLamps.Add((s, lamp));
        }

        SpawnRoadSign(grid, path, headings, DistanceAt(dialogueDuration, DriveBumpAt) + 4f, "BlackMDecorRoadRailCrossing");

        SpawnRoadSign(grid, path, headings, DistanceAt(duration, 0.88f) + 10f, "BlackMDecorRoadSignCheckpoint");
    }

    private static float DistanceAt(float duration, float fraction)
    {
        return DriveRoadLead + BlackMArrivalDrive.Speed * duration * fraction;
    }

    private void SpawnRoadSign(EntityUid grid, List<Vector2> path, List<float> headings, float distance, string proto)
    {
        var i = Math.Clamp((int) (distance / DrivePathStep), 0, path.Count - 1);
        var pos = PointBeside(path, headings, i, DriveShoulderHalf + 1.2f, 0f);
        Spawn(proto, new EntityCoordinates(grid, pos));
    }

    private static Vector2 PointBeside(List<Vector2> path, List<float> headings, int index, float lateral, float along)
    {
        index = Math.Clamp(index, 0, path.Count - 1);
        var h = headings[index];
        var dir = new Vector2(MathF.Sin(h), MathF.Cos(h));
        var right = new Vector2(dir.Y, -dir.X);
        return path[index] + right * lateral + dir * along;
    }

    private static bool IsClearOfRoad(List<Vector2> path, int index, Vector2 pos, float minDistance)
    {
        var sq = minDistance * minDistance;
        var from = Math.Max(0, index - 120);
        var to = Math.Min(path.Count - 1, index + 120);
        for (var i = from; i <= to; i += 2)
        {
            if ((path[i] - pos).LengthSquared() < sq)
                return false;
        }

        return true;
    }

    private void PlaceCarOnRoad(EntityUid car, BlackMArrivalDriveStateComponent state, float distance)
    {
        if (state.Path.Count < 2)
            return;

        var f = Math.Clamp(distance / DrivePathStep, 0f, state.Path.Count - 1.001f);
        var i = (int) f;
        var k = f - i;

        var pos = Vector2.Lerp(state.Path[i], state.Path[i + 1], k);
        var h = state.Headings[i] + (state.Headings[i + 1] - state.Headings[i]) * k;
        var dir = new Vector2(MathF.Sin(h), MathF.Cos(h));

        _xform.SetLocalPosition(car, pos);
        _xform.SetLocalRotation(car, dir.ToWorldAngle());
    }

    private List<BlackMArrivalDriveBeat> BuildDriveScript(EntityUid mob, ProtoId<JobPrototype> job, float duration, bool checkpoint)
    {
        var name = Name(mob);
        var jobName = _proto.TryIndex(job, out var jobProto) ? jobProto.LocalizedName : job.Id;
        var script = new List<BlackMArrivalDriveBeat>(DriveBeats.Length + 2);

        for (var i = 0; i < DriveBeats.Length; i++)
        {
            var beat = DriveBeats[i];
            if (!checkpoint && beat.Key == "dispatch")
                continue;

            var keyName = !checkpoint && beat.Key == "arrive" ? "arrive-direct" : beat.Key;
            var optional = beat.Optional && (checkpoint || beat.Key != "arrive");

            var key = $"blackm-arrival-drive-{keyName}-{_random.Next(1, beat.Variants + 1)}";
            if (beat.Chain is not { } chain)
            {
                script.Add(new BlackMArrivalDriveBeat
                {
                    At = beat.At * duration,
                    Text = Loc.GetString(key, ("name", name), ("job", jobName)),
                    Jolt = beat.At == DriveBumpAt ? 0.55f : 0f,
                    Optional = optional,
                });
                continue;
            }

            for (var line = 0; line < chain.Length; line++)
            {
                script.Add(new BlackMArrivalDriveBeat
                {
                    At = beat.At * duration + line * DriveChainGap,
                    Text = Loc.GetString($"{key}-{line + 1}", ("name", name), ("job", jobName)),
                    Speaker = chain[line],
                    Group = i + 1,
                    Optional = optional,
                });
            }
        }

        return script;
    }

    private void UpdateArrivalDrive(TimeSpan now)
    {
        _driveFinished.Clear();

        var query = EntityQueryEnumerator<BlackMArrivalDriveStateComponent, BMCarComponent>();
        while (query.MoveNext(out var car, out var state, out var carComp))
        {
            if (state.Releasing)
                continue;

            if (state.Rider is not { } rider || TerminatingOrDeleted(rider))
            {
                _driveFinished.Add(car);
                continue;
            }

            if (!state.Started)
            {
                if (!HasComp<ActorComponent>(rider) && now - state.Spawned < DriveAttachTimeout)
                    continue;

                StartDriveTimeline(car, state, rider, now);
            }

            if (!carComp.Passengers.Contains(rider) && Transform(rider).MapUid == Transform(car).MapUid)
            {
                var passengers = _container.EnsureContainer<Container>(car, carComp.PassengerContainerId);
                if (_container.Insert(rider, passengers))
                    StripDriveActions(car, carComp, rider);
            }

            var t = (float) (now - state.Start).TotalSeconds;

            var distance = GetDriveDistance(state, now, t, out var speed);
            PlaceCarOnRoad(car, state, distance);
            SyncDriveFakeSpeed(car, state, speed);

            if (!state.IntroFaded && t >= DriveIntroHold)
            {
                state.IntroFaded = true;
                SendFade(new[] { rider }, false, DriveIntroFadeTime);
            }

            if (now >= state.NextSync)
            {
                state.NextSync = now + DriveSyncPeriod;
                RaiseToRider(rider, new BlackMElevatorRideEvent(true, DriveRideIntensity));
            }

            while (state.NextBeat < state.Script.Count && t >= state.Script[state.NextBeat].At)
            {
                var beat = state.Script[state.NextBeat];
                if (beat.Kind == BlackMArrivalDriveBeatKind.GManVanish)
                    VanishGMan(state, now);
                else if (beat.Kind == BlackMArrivalDriveBeatKind.Tremor)
                    DriveTremor(car, state, rider, now);
                else
                    DriverSay(car, rider, beat);

                state.NextBeat++;
            }

            UpdateDriveTremor(state, now);

            var checkpointDone = UpdateArrivalDriveEvents(car, state, rider, now, t);

            if (state.Checkpoint)
            {
                if (checkpointDone)
                    _driveFinished.Add(car);

                continue;
            }

            if (!state.OutroFaded && t >= state.Duration - DriveOutroFadeTime - 0.4f)
            {
                state.OutroFaded = true;
                SendFade(new[] { rider }, true, DriveOutroFadeTime);
            }

            if (t >= state.Duration)
                _driveFinished.Add(car);
        }

        foreach (var car in _driveFinished)
        {
            if (TryComp(car, out BlackMArrivalDriveStateComponent? state))
                FinishArrivalDrive(car, state);
        }

        _driveFinished.Clear();
    }

    private void StartDriveTimeline(EntityUid car, BlackMArrivalDriveStateComponent state, EntityUid rider, TimeSpan now)
    {
        state.Started = true;
        state.Start = now;
        state.NextSync = now;

        if (Transform(car).MapUid is { } driveMap)
            _noSpace.Refill(driveMap);

        SendFade(new[] { rider }, true, 0.01f, Loc.GetString("blackm-arrival-drive-intro"));
        RaiseToRider(rider, new BlackMArrivalDriveEvent(true, GetNetEntity(car), state.Duration, state.Checkpoint));
    }

    private void DriverSay(EntityUid car, EntityUid rider, BlackMArrivalDriveBeat beat)
    {
        if (beat.Jolt > 0f)
            RaiseToRider(rider, new BlackMElevatorJoltEvent(beat.Jolt));

        if (string.IsNullOrEmpty(beat.Text))
            return;

        var radio = beat.Speaker == Radio;
        var speaker = Loc.GetString(radio ? "blackm-arrival-drive-radio-name" : "blackm-arrival-drive-driver");
        if (radio)
        {
            _audio.PlayPvs(DriveRadioBlip, car, AudioParams.Default.WithVolume(-6f));
            RaiseToRider(rider, new BlackMArrivalDriveRadioFxEvent(BlackMArrivalDriveRadioFx.Interference, 0.6f));
        }

        RaiseToRider(rider, new BlackMArrivalDriveRadioFxEvent(BlackMArrivalDriveRadioFx.Duck, DriveReadTime(beat.Text)));

        _chatSystem.TrySendInGameICMessage(car, beat.Text, InGameICChatType.Speak,
            hideChat: false, nameOverride: speaker, ignoreActionBlocker: true);
    }

    private void FinishArrivalDrive(EntityUid car, BlackMArrivalDriveStateComponent state, bool deleteCar = true)
    {
        if (state.Releasing)
            return;

        state.Releasing = true;

        if (state.Rider is { } rider && !TerminatingOrDeleted(rider))
        {
            RaiseToRider(rider, new BlackMArrivalDriveEvent(false, GetNetEntity(car), 0f));
            RaiseToRider(rider, new BlackMElevatorRideEvent(false, 0f));

            RemComp<BlackMArrivalDriveRiderComponent>(rider);

            if (TryComp(car, out BMCarComponent? carComp) && carComp.Passengers.Contains(rider))
                _container.Remove(rider, carComp.Passengers, force: true);

            SendToElevator(state.Station, rider);
            SendFade(new[] { rider }, false, DriveFadeInAtElevator, string.Empty);

            var finished = new BlackMArrivalDriveFinishedEvent();
            RaiseLocalEvent(rider, ref finished);
        }

        if (TryComp(state.Station, out BlackMElevatorStationComponent? cfg))
            cfg.ArrivalDriveSlots.Remove(state.Slot);

        if (deleteCar)
            QueueDel(car);
        else if (!TerminatingOrDeleted(car))
            RemComp<SpeechBarksComponent>(car);

        if (state.Road is { } road && !TerminatingOrDeleted(road))
            QueueDel(road);
    }

    private void SendToElevator(EntityUid station, EntityUid mob)
    {
        if (!TryComp(station, out BlackMElevatorStationComponent? cfg)
            || !EnsureElevator(station, cfg, out var elevator, out var comp))
        {
            Log.Warning($"Arrival drive: no elevator for {ToPrettyString(mob)}, leaving where they are.");
            return;
        }

        EntityCoordinates coords;
        if (Transform(elevator).GridUid is not { } grid || !TryPickSpawn(grid, out coords))
            coords = Transform(elevator).Coordinates;

        _xform.SetCoordinates(mob, coords);
        RegisterPassenger(elevator, comp, mob);
    }

    private void StripDriveActions(EntityUid car, BMCarComponent carComp, EntityUid rider)
    {
        _actions.RemoveProvidedActions(rider, car);

        if (!carComp.OccupantActions.Remove(rider, out var list))
            return;

        foreach (var action in list)
        {
            QueueDel(action);
        }
    }

    private void RaiseToRider(EntityUid rider, EntityEventArgs ev)
    {
        if (TryComp(rider, out ActorComponent? actor))
            RaiseNetworkEvent(ev, actor.PlayerSession);
    }
}
