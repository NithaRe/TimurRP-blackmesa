using System.Numerics;
using Content.Server._BlackM.Passport;
using Content.Server.Chat.Systems;
using Content.Shared._BlackM.Elevator;
using Content.Shared._BlackM.Passport;
using Content.Shared._BlackM.WalkBob;
using Content.Shared.Chat;
using Content.Shared.DoAfter;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._BlackM.Elevator;

public enum BlackMArrivalDriveBeatKind : byte
{
    Say,
    GManVanish,

    Tremor,
}

public enum BlackMArrivalDriveStepKind : byte
{
    Say,
    HandOver,
    Ask,
    Sound,
    Track,
    Wait,
    Leave,
}

public sealed class BlackMArrivalDriveCheckpointStep
{
    public float Delay;
    public BlackMArrivalDriveStepKind Kind;
    public int Who;
    public string Text = string.Empty;
    public int Question;
    public SoundSpecifier? Sound;
    public List<BlackMArrivalDriveGuardAction>? Actions;
}

public enum BlackMArrivalDriveGuardActionKind : byte
{
    Walk,
    Inspect,
}

public sealed class BlackMArrivalDriveGuardAction
{
    public float Delay;
    public BlackMArrivalDriveGuardActionKind Kind;
    public List<Vector2> Route = new();
    public float Duration;
    public string Text = string.Empty;
}

public sealed class BlackMArrivalDriveGuard
{
    public EntityUid Uid;
    public string Name = string.Empty;
    public bool Flashlight;
    public float Speed = 2.1f;

    public Vector2 Post;
    public Vector2 Home;

    public readonly Queue<Vector2> Route = new();
    public readonly Queue<BlackMArrivalDriveGuardAction> Actions = new();
    public TimeSpan? ActionReadyAt;
    public TimeSpan BusyUntil;

    public bool Patrol;
    public Vector2 PatrolA;
    public Vector2 PatrolB;
    public bool PatrolToB;
    public TimeSpan NextPatrol;

    public Angle Facing;
    public float Glance;
    public TimeSpan NextGlance;
    public TimeSpan NextFootstep;
}

public sealed partial class BlackMElevatorSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PassportSystem _passport = default!;
    [Dependency] private SharedDoAfterSystem _driveDoAfter = default!;

    private const string DriveGManProto = "BlackMArrivalDriveGMan";
    private const string DriveGuardProto = "BlackMArrivalDriveGuardFlashlight";
    private const string DriveGuardArmedProto = "BlackMArrivalDriveGuardArmed";
    private const string DrivePassportSlot = "passport";

    private const float DriveGManWindowFrom = 0.27f;
    private const float DriveGManWindowTo = 0.37f;
    private const float DriveGManVanishDelay = 1f;
    private const float DriveGManFlicker = 0.18f;

    private const float DriveTremorChance = 0.6f;
    private const float DriveTremorMinAt = 0.44f;
    private const float DriveTremorMaxAt = 0.54f;
    private const float DriveTremorJolt = 1f;
    private const float DriveTremorInterference = 3.2f;
    private const float DriveTremorLampsBehind = 12f;
    private const float DriveTremorLampsAhead = 48f;
    private const int DriveTremorGroup = 100;
    private static readonly SoundPathSpecifier DriveTremorSound = new("/Audio/Effects/explosionfar.ogg");

    private const float DriveBrakeTime = 4f;
    private const float DriveLeaveAccel = 3f;
    private const float DriveLeaveFadeDelay = 1.6f;
    private const float DriveAnswerTimeout = 7f;
    private const float DriveCheckpointMaxTime = 120f;
    private const float DriveGuardWaitTimeout = 30f;
    private const float DriveGuardAhead = 4.6f;

    private const float DriveCarSide = 1.4f;
    private const float DriveCarFront = 2.6f;
    private const float DriveTrunkInspectionDistance = 1.25f;

    private const float DriveGuardPatrolSpeed = 1.3f;
    private const float DriveGuardWalkSpeed = 2.1f;
    private const float DriveGuardHurrySpeed = 3.2f;

    private static readonly SoundCollectionSpecifier DriveCheckpointCough = new("MaleCoughs");
    private static readonly SoundCollectionSpecifier DriveCheckpointWhistle = new("Whistles");

    private static readonly SoundCollectionSpecifier DriveGuardFootstep = new("FootstepFloor");

    private readonly List<(float Distance, EntityUid Lamp)> _driveLitLamps = new();

    private void InitializeArrivalDriveEvents()
    {
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, EntitySpokeEvent>(OnDriveRiderSpoke);
    }

    private void SetupArrivalDriveEvents(BlackMArrivalDriveStateComponent state, BlackMElevatorStationComponent cfg,
        ProtoId<JobPrototype> job)
    {
        state.JobName = _proto.TryIndex(job, out var jobProto) ? jobProto.LocalizedName : job.Id;
        state.LastFakeSpeed = BlackMArrivalDrive.Speed;

        if (_random.Prob(Math.Clamp(cfg.ArrivalDriveGManChance, 0f, 1f)))
            TrySetupGMan(state);

        state.DriveLamps.Clear();
        state.DriveLamps.AddRange(_driveLitLamps);
        if (_random.Prob(DriveTremorChance))
            TrySetupTremor(state);

        state.Script.Sort((a, b) => a.At.CompareTo(b.At));

        state.Checkpoint = cfg.ArrivalDriveCheckpoint && state.Road != null && state.Path.Count > 2;
        if (state.Checkpoint)
        {
            state.BrakeStart = Math.Max(0f, state.Duration - DriveBrakeTime);
            state.StopDistance = DriveRoadLead + BlackMArrivalDrive.Speed * (state.BrakeStart + DriveBrakeTime * 0.5f);
            BuildCheckpoint(state);
        }

        var limit = state.Checkpoint
            ? state.BrakeStart - 0.5f
            : state.Duration - DriveOutroFadeTime - 1f;
        SpaceOutDriveScript(state, limit);

        _driveLitLamps.Clear();
    }

    private static float DriveReadTime(string text)
    {
        return Math.Clamp(1.6f + text.Length * 0.065f, 3.2f, 7.5f);
    }

    private void SpaceOutDriveScript(BlackMArrivalDriveStateComponent state, float limit)
    {
        var script = state.Script;
        foreach (var beat in script)
            beat.BaseAt = beat.At;

        var droppedGroups = new HashSet<int>();
        var dropped = new HashSet<BlackMArrivalDriveBeat>();

        void Drop(BlackMArrivalDriveBeat beat)
        {
            if (beat.Jolt > 0f)
            {
                beat.Text = string.Empty;
                beat.At = beat.BaseAt;
                return;
            }

            if (beat.Group != 0)
                droppedGroups.Add(beat.Group);
            else
                dropped.Add(beat);
        }

        bool IsDropped(BlackMArrivalDriveBeat beat) =>
            dropped.Contains(beat) || beat.Group != 0 && droppedGroups.Contains(beat.Group);

        for (var pass = 0; pass < script.Count + 1; pass++)
        {
            var changed = false;
            var free = 0f;

            foreach (var beat in script)
            {
                if (IsDropped(beat) || beat.Kind != BlackMArrivalDriveBeatKind.Say || string.IsNullOrEmpty(beat.Text))
                    continue;

                var at = MathF.Max(beat.BaseAt, free);
                var late = at > beat.BaseAt + 0.05f;
                if (at > limit || late && beat.Optional)
                {
                    Drop(beat);
                    changed = true;
                    break;
                }

                beat.At = at;
                free = at + DriveReadTime(beat.Text);
            }

            if (!changed)
                break;

            foreach (var beat in script)
            {
                if (beat.Kind == BlackMArrivalDriveBeatKind.Say)
                    beat.At = beat.BaseAt;
            }
        }

        script.RemoveAll(IsDropped);

        var order = new Dictionary<BlackMArrivalDriveBeat, int>(script.Count);
        for (var i = 0; i < script.Count; i++)
            order[script[i]] = i;

        script.Sort((a, b) =>
        {
            var cmp = a.At.CompareTo(b.At);
            return cmp != 0 ? cmp : order[a].CompareTo(order[b]);
        });
    }

    private void TrySetupTremor(BlackMArrivalDriveStateComponent state)
    {
        var at = _random.NextFloat(DriveTremorMinAt, DriveTremorMaxAt) * state.Duration;

        foreach (var beat in state.Script)
        {
            if (beat.Kind == BlackMArrivalDriveBeatKind.GManVanish && at > beat.At - 9f && at < beat.At + 12f)
                return;
        }

        bool Overlaps(BlackMArrivalDriveBeat b) => b.At > at - 3f && b.At < at + 11f;

        var groups = new HashSet<int>();
        foreach (var beat in state.Script)
        {
            if (beat.Kind == BlackMArrivalDriveBeatKind.Say && beat.Group != 0 && Overlaps(beat))
                groups.Add(beat.Group);
        }

        foreach (var beat in state.Script)
        {
            if (beat.Jolt > 0f && Overlaps(beat))
                beat.Text = string.Empty;
        }

        state.Script.RemoveAll(b => b.Kind == BlackMArrivalDriveBeatKind.Say && b.Jolt <= 0f
                                    && (Overlaps(b) || b.Group != 0 && groups.Contains(b.Group)));

        state.Script.Add(new BlackMArrivalDriveBeat
        {
            At = at,
            Kind = BlackMArrivalDriveBeatKind.Tremor,
            Group = DriveTremorGroup,
        });
        state.Script.Add(new BlackMArrivalDriveBeat
        {
            At = at + 1.2f,
            Text = DriveLine("blackm-arrival-drive-tremor", 3),
            Group = DriveTremorGroup,
        });
        state.Script.Add(new BlackMArrivalDriveBeat
        {
            At = at + 4.5f,
            Text = DriveLine("blackm-arrival-drive-tremor-radio", 2),
            Speaker = BlackMArrivalDriveSpeaker.Radio,
            Group = DriveTremorGroup + 1,
            Optional = true,
        });
        state.Script.Add(new BlackMArrivalDriveBeat
        {
            At = at + 8.5f,
            Text = DriveLine("blackm-arrival-drive-tremor-after", 3),
            Group = DriveTremorGroup + 1,
            Optional = true,
        });
    }

    private void DriveTremor(EntityUid car, BlackMArrivalDriveStateComponent state, EntityUid rider, TimeSpan now)
    {
        RaiseToRider(rider, new BlackMElevatorJoltEvent(DriveTremorJolt));
        RaiseToRider(rider, new BlackMArrivalDriveRadioFxEvent(BlackMArrivalDriveRadioFx.Interference, DriveTremorInterference));
        _audio.PlayPvs(DriveTremorSound, car, AudioParams.Default.WithVolume(-4f));

        var elapsed = (float) (now - state.Start).TotalSeconds;
        var distance = GetDriveDistance(state, now, elapsed, out _);
        foreach (var (lampDistance, lamp) in state.DriveLamps)
        {
            if (lampDistance < distance - DriveTremorLampsBehind || lampDistance > distance + DriveTremorLampsAhead)
                continue;

            if (TerminatingOrDeleted(lamp) || lamp == state.GManLamp)
                continue;

            var t = _random.NextFloat(0f, 0.25f);
            var flicks = _random.Next(1, 4);
            for (var i = 0; i < flicks; i++)
            {
                state.TremorFlickers.Add((lamp, now + TimeSpan.FromSeconds(t), false));
                t += _random.NextFloat(0.06f, 0.22f);
                state.TremorFlickers.Add((lamp, now + TimeSpan.FromSeconds(t), true));
                t += _random.NextFloat(0.08f, 0.3f);
            }
        }
    }

    private void UpdateDriveTremor(BlackMArrivalDriveStateComponent state, TimeSpan now)
    {
        for (var i = state.TremorFlickers.Count - 1; i >= 0; i--)
        {
            var (lamp, at, on) = state.TremorFlickers[i];
            if (now < at)
                continue;

            state.TremorFlickers.RemoveAt(i);
            if (!TerminatingOrDeleted(lamp) && _lights.TryGetLight(lamp, out var light))
                _lights.SetEnabled(lamp, on, light);
        }
    }

    private void TrySetupGMan(BlackMArrivalDriveStateComponent state)
    {
        if (state.Road is not { } road)
            return;

        var from = DistanceAt(state.Duration, DriveGManWindowFrom);
        var to = DistanceAt(state.Duration, DriveGManWindowTo);

        var candidates = new List<(float Distance, EntityUid Lamp)>();
        foreach (var lamp in _driveLitLamps)
        {
            if (lamp.Distance >= from && lamp.Distance <= to && !TerminatingOrDeleted(lamp.Lamp))
                candidates.Add(lamp);
        }

        if (candidates.Count == 0)
            return;

        var (distance, lampUid) = _random.Pick(candidates);
        var index = (int) (distance / DrivePathStep);

        var pos = PointBeside(state.Path, state.Headings, index, DriveShoulderHalf + 1.7f, -0.4f);
        state.GMan = Spawn(DriveGManProto, new EntityCoordinates(road, pos));
        state.GManLamp = lampUid;

        var vanish = (distance - DriveRoadLead) / BlackMArrivalDrive.Speed + DriveGManVanishDelay;

        bool Overlaps(BlackMArrivalDriveBeat b) => b.At > vanish - 2.5f && b.At < vanish + 8.5f;

        var groups = new HashSet<int>();
        foreach (var beat in state.Script)
        {
            if (beat.Kind == BlackMArrivalDriveBeatKind.Say && beat.Group != 0 && Overlaps(beat))
                groups.Add(beat.Group);
        }

        foreach (var beat in state.Script)
        {
            if (beat.Jolt > 0f && Overlaps(beat))
                beat.Text = string.Empty;
        }

        state.Script.RemoveAll(b => b.Kind == BlackMArrivalDriveBeatKind.Say && b.Jolt <= 0f
                                    && (Overlaps(b) || b.Group != 0 && groups.Contains(b.Group)));

        state.Script.Add(new BlackMArrivalDriveBeat { At = vanish, Kind = BlackMArrivalDriveBeatKind.GManVanish });
        state.Script.Add(new BlackMArrivalDriveBeat { At = vanish + 1.4f, Text = Loc.GetString("blackm-arrival-drive-gman-1") });
        state.Script.Add(new BlackMArrivalDriveBeat { At = vanish + 4.6f, Text = DriveLine("blackm-arrival-drive-gman-after", 3) });
    }

    private void VanishGMan(BlackMArrivalDriveStateComponent state, TimeSpan now)
    {
        if (state.GMan is { } gman && !TerminatingOrDeleted(gman))
            QueueDel(gman);

        state.GMan = null;

        if (state.GManLamp is { } lamp && !TerminatingOrDeleted(lamp) && _lights.TryGetLight(lamp, out var light))
        {
            _lights.SetEnabled(lamp, false, light);
            state.GManLampOn = now + TimeSpan.FromSeconds(DriveGManFlicker);
        }
    }

    private int DriveStopIndex(BlackMArrivalDriveStateComponent state)
    {
        return Math.Clamp((int) (state.StopDistance / DrivePathStep), 0, state.Path.Count - 1);
    }

    private Vector2 DriveStopPoint(BlackMArrivalDriveStateComponent state, float lateral, float along)
    {
        return PointBeside(state.Path, state.Headings, DriveStopIndex(state), lateral, along);
    }

    private void BuildCheckpoint(BlackMArrivalDriveStateComponent state)
    {
        if (state.Road is not { } road)
            return;

        state.Guards.Clear();

        var aPost = DriveStopPoint(state, 0f, DriveGuardAhead);
        var a = Spawn(DriveGuardProto, new EntityCoordinates(road, aPost));
        state.Guards.Add(new BlackMArrivalDriveGuard
        {
            Uid = a,
            Name = Loc.GetString("blackm-arrival-drive-guard"),
            Flashlight = true,
            Post = aPost,
            Home = DriveStopPoint(state, DriveRoadHalf + 1.0f, 2.0f),
        });

        var bPost = DriveStopPoint(state, -DriveShoulderHalf, 2.6f);
        var b = Spawn(DriveGuardArmedProto, new EntityCoordinates(road, bPost));
        state.Guards.Add(new BlackMArrivalDriveGuard
        {
            Uid = b,
            Name = Loc.GetString("blackm-arrival-drive-guard-armed"),
            Post = bPost,
            Home = bPost,
            Patrol = true,
            PatrolA = DriveStopPoint(state, -DriveShoulderHalf, 0.4f),
            PatrolB = DriveStopPoint(state, -DriveShoulderHalf - 0.3f, 4.8f),
        });

        Spawn(DriveStreetlightLit, new EntityCoordinates(road, DriveStopPoint(state, -(DriveShoulderHalf + 0.9f), 5.5f)));
    }

    private float GetDriveDistance(BlackMArrivalDriveStateComponent state, TimeSpan now, float t, out float speed)
    {
        const float v = BlackMArrivalDrive.Speed;

        if (!state.Checkpoint)
        {
            speed = v;
            return DriveRoadLead + v * t;
        }

        switch (state.Phase)
        {
            case 0:
            {
                if (t < state.BrakeStart)
                {
                    speed = v;
                    return DriveRoadLead + v * t;
                }

                var u = MathF.Min(t - state.BrakeStart, DriveBrakeTime);
                speed = v * (1f - u / DriveBrakeTime);
                return DriveRoadLead + v * state.BrakeStart + v * (u - u * u / (2f * DriveBrakeTime));
            }
            case 1:
                speed = 0f;
                return state.StopDistance;
            default:
            {
                var w = (float) (now - state.PhaseStart).TotalSeconds;
                if (w < DriveLeaveAccel)
                {
                    speed = v * w / DriveLeaveAccel;
                    return state.StopDistance + v * w * w / (2f * DriveLeaveAccel);
                }

                speed = v;
                return state.StopDistance + v * DriveLeaveAccel * 0.5f + v * (w - DriveLeaveAccel);
            }
        }
    }

    private void SyncDriveFakeSpeed(EntityUid car, BlackMArrivalDriveStateComponent state, float speed)
    {
        var stopped = speed <= 0.01f;
        if (MathF.Abs(speed - state.LastFakeSpeed) < 0.25f && !(stopped && state.LastFakeSpeed > 0f))
            return;

        state.LastFakeSpeed = stopped ? 0f : speed;
        if (!TryComp(car, out BlackMArrivalDriveCarComponent? fake))
            return;

        fake.FakeSpeed = state.LastFakeSpeed;
        Dirty(car, fake);
    }

    private bool UpdateArrivalDriveEvents(EntityUid car, BlackMArrivalDriveStateComponent state, EntityUid rider,
        TimeSpan now, float t)
    {
        if (state.GManLampOn is { } lampOn && now >= lampOn)
        {
            state.GManLampOn = null;
            if (state.GManLamp is { } lamp && !TerminatingOrDeleted(lamp) && _lights.TryGetLight(lamp, out var light))
                _lights.SetEnabled(lamp, true, light);
        }

        if (!state.Checkpoint)
            return false;

        var finished = false;
        switch (state.Phase)
        {
            case 0:
                if (!state.Approaching && t >= state.BrakeStart)
                {
                    state.Approaching = true;
                    RaiseToRider(rider, new BlackMArrivalDrivePhaseEvent(BlackMArrivalDrivePhase.Checkpoint));
                    SetGuardLight(state, true);

                    foreach (var guard in state.Guards)
                    {
                        guard.Patrol = false;
                        guard.NextPatrol = TimeSpan.Zero;
                        guard.Route.Clear();
                        guard.Route.Enqueue(guard.Post);
                        guard.Speed = DriveGuardHurrySpeed;
                    }
                }

                if (!state.StopCalled && t >= state.BrakeStart + 2f)
                {
                    state.StopCalled = true;
                    GuardSay(state, 0, DriveLine("blackm-arrival-drive-guard-stop", 3));
                }

                if (t >= state.Duration)
                {
                    state.Phase = 1;
                    state.PhaseStart = now;
                    BuildCheckpointSteps(car, state, rider);
                    state.NextStep = 0;
                    state.NextStepAt = now + TimeSpan.FromSeconds(state.Steps.Count > 0 ? state.Steps[0].Delay : 0f);
                }
                break;

            case 1:
                UpdateCheckpointSteps(car, state, rider, now);
                break;

            default:
            {
                var w = (float) (now - state.PhaseStart).TotalSeconds;
                if (!state.OutroFaded && w >= DriveLeaveFadeDelay)
                {
                    state.OutroFaded = true;
                    SendFade(new[] { rider }, true, DriveOutroFadeTime);
                    RaiseToRider(rider, new BlackMArrivalDrivePhaseEvent(BlackMArrivalDrivePhase.Outro));
                }

                finished = w >= DriveLeaveFadeDelay + DriveOutroFadeTime + 0.4f;
                break;
            }
        }

        UpdateDriveGuards(car, state, now);
        return finished;
    }

    private void UpdateCheckpointSteps(EntityUid car, BlackMArrivalDriveStateComponent state, EntityUid rider, TimeSpan now)
    {
        if ((now - state.PhaseStart).TotalSeconds > DriveCheckpointMaxTime)
        {
            StartDriveLeaving(state, now);
            return;
        }

        if (state.AwaitingAnswer)
        {
            if (now < state.AnswerDeadline)
                return;

            state.AwaitingAnswer = false;
            var answer = Loc.GetString($"blackm-arrival-drive-guard-qa-{state.AnswerQuestion}");
            DriverSayText(car, answer);
            state.NextStepAt = now + TimeSpan.FromSeconds(DriveReadTime(answer));
            return;
        }

        while (state.Phase == 1 && !state.AwaitingAnswer && state.NextStep < state.Steps.Count && now >= state.NextStepAt)
        {
            var step = state.Steps[state.NextStep];

            if (step.Kind == BlackMArrivalDriveStepKind.Wait)
            {
                state.WaitStarted ??= now;
                if (!DriveGuardsIdle(state, step.Who, now)
                    && (now - state.WaitStarted.Value).TotalSeconds < DriveGuardWaitTimeout)
                {
                    break;
                }

                state.WaitStarted = null;
            }

            state.NextStep++;
            ExecuteCheckpointStep(car, state, rider, step, now);

            if (!state.AwaitingAnswer && state.NextStep < state.Steps.Count)
                state.NextStepAt = now + TimeSpan.FromSeconds(state.Steps[state.NextStep].Delay);
        }

        if (state.Phase == 1 && !state.AwaitingAnswer && state.NextStep >= state.Steps.Count && now >= state.NextStepAt)
            StartDriveLeaving(state, now);
    }

    private void ExecuteCheckpointStep(EntityUid car, BlackMArrivalDriveStateComponent state, EntityUid rider,
        BlackMArrivalDriveCheckpointStep step, TimeSpan now)
    {
        switch (step.Kind)
        {
            case BlackMArrivalDriveStepKind.Say:
                if (step.Who < 0)
                    DriverSayText(car, step.Text);
                else
                    GuardSay(state, step.Who, step.Text);
                break;

            case BlackMArrivalDriveStepKind.HandOver:
                state.FlashlightCalm = true;
                _popup.PopupEntity(Loc.GetString("blackm-arrival-drive-checkpoint-hand-over"), rider, rider, PopupType.Medium);
                break;

            case BlackMArrivalDriveStepKind.Ask:
                if (!TryGetDriveGuard(state, step.Who, out _))
                    break;

                state.FlashlightCalm = true;
                GuardSay(state, step.Who, step.Text);
                _popup.PopupEntity(Loc.GetString("blackm-arrival-drive-checkpoint-answer-hint"), rider, rider, PopupType.Medium);
                state.AwaitingAnswer = true;
                state.AnswerQuestion = step.Question;
                state.AnswerDeadline = now + TimeSpan.FromSeconds(DriveAnswerTimeout);
                break;

            case BlackMArrivalDriveStepKind.Sound:
                if (step.Sound != null)
                {
                    var source = TryGetDriveGuard(state, step.Who, out var g) ? g.Uid : car;
                    _audio.PlayPvs(step.Sound, source);
                }
                break;

            case BlackMArrivalDriveStepKind.Track:
                if (step.Actions != null && TryGetDriveGuard(state, step.Who, out var tracked))
                {
                    foreach (var action in step.Actions)
                        tracked.Actions.Enqueue(action);
                }
                break;

            case BlackMArrivalDriveStepKind.Wait:
                break;

            case BlackMArrivalDriveStepKind.Leave:
                StartDriveLeaving(state, now);
                break;
        }
    }

    private void BuildCheckpointSteps(EntityUid car, BlackMArrivalDriveStateComponent state, EntityUid rider)
    {
        const int a = 0;
        const int b = 1;
        const int driver = -1;

        var steps = state.Steps;
        steps.Clear();

        var carMatrix = Transform(car).LocalMatrix;
        Vector2 P(float lateral, float along) => Vector2.Transform(new Vector2(-lateral, -along), carMatrix);

        string? lastSay = null;

        void Add(float delay, BlackMArrivalDriveStepKind kind, int who = 0, string text = "", int question = 0,
            SoundSpecifier? sound = null, List<BlackMArrivalDriveGuardAction>? actions = null)
        {
            lastSay = null;
            steps.Add(new BlackMArrivalDriveCheckpointStep
            {
                Delay = delay,
                Kind = kind,
                Who = who,
                Text = text,
                Question = question,
                Sound = sound,
                Actions = actions,
            });
        }

        void Say(float delay, int who, string text)
        {
            if (lastSay != null && delay > 0f)
                delay = MathF.Max(delay, DriveReadTime(lastSay));

            Add(delay, BlackMArrivalDriveStepKind.Say, who, text);
            lastSay = text;
        }

        BlackMArrivalDriveGuardAction Walk(float delay, params Vector2[] route) => new()
        {
            Delay = delay,
            Kind = BlackMArrivalDriveGuardActionKind.Walk,
            Route = new List<Vector2>(route),
        };

        BlackMArrivalDriveGuardAction Inspect(float delay, float duration, string popupKey) => new()
        {
            Delay = delay,
            Kind = BlackMArrivalDriveGuardActionKind.Inspect,
            Duration = duration,
            Text = Loc.GetString(popupKey),
        };

        Say(0.6f, a, DriveLine("blackm-arrival-drive-guard-hello", 3));
        Say(2.4f, driver, DriveLine("blackm-arrival-drive-guard-driver", 2, ("job", state.JobName)));
        var greeting = _random.Next(1, 5);
        Say(2.4f, b, Loc.GetString($"blackm-arrival-drive-guard2-hello-{greeting}"));
        Say(2.4f, driver, Loc.GetString($"blackm-arrival-drive-guard2-driver-{greeting}"));

        Add(0.8f, BlackMArrivalDriveStepKind.Track, a, actions: new List<BlackMArrivalDriveGuardAction>
        {
            Walk(0f, P(1.2f, DriveGuardAhead - 1.0f), P(DriveCarSide + 0.1f, DriveCarFront - 0.2f), P(DriveCarSide, 0.3f)),
        });

        Add(0.3f, BlackMArrivalDriveStepKind.Track, b, actions: new List<BlackMArrivalDriveGuardAction>
        {
            Walk(0f, P(-2.4f, 2.4f), P(-DriveCarSide, 0.6f)),
        });
        Add(0.2f, BlackMArrivalDriveStepKind.Wait, b);
        var trunk = _random.Next(1, 4);
        Say(0.4f, b, Loc.GetString($"blackm-arrival-drive-guard2-trunk-{trunk}"));
        Say(2.2f, driver, Loc.GetString($"blackm-arrival-drive-guard2-trunk-driver-{trunk}"));

        Add(0.8f, BlackMArrivalDriveStepKind.Track, b, actions: new List<BlackMArrivalDriveGuardAction>
        {
            Walk(0f, P(-DriveCarSide, -DriveTrunkInspectionDistance), P(-0.15f, -DriveTrunkInspectionDistance)),
            Inspect(0.2f, 5f, "blackm-arrival-drive-guard-do-trunk"),
            Walk(0.6f, P(-DriveCarSide, -DriveTrunkInspectionDistance), P(-DriveCarSide - 0.2f, -0.6f)),
            Inspect(0.2f, 3.5f, "blackm-arrival-drive-guard-do-bottom"),
            Walk(0.5f, P(-DriveCarSide, DriveCarFront - 0.3f), P(-0.7f, DriveCarFront + 0.4f)),
            Inspect(0.2f, 2.5f, "blackm-arrival-drive-guard-do-plates"),
            Walk(0.6f, P(-2.4f, DriveCarFront + 0.2f), state.Guards.Count > b ? state.Guards[b].Home : P(-DriveShoulderHalf, 2.6f)),
        });

        Add(0.2f, BlackMArrivalDriveStepKind.Wait, a);
        Say(0.5f, a, DriveLine("blackm-arrival-drive-guard-docs", 2));

        if (TryGetRiderPassport(rider, out var passport))
        {
            var shown = _passport.BuildState(passport);

            Add(2.0f, BlackMArrivalDriveStepKind.HandOver);
            Add(0.6f, BlackMArrivalDriveStepKind.Track, a, actions: new List<BlackMArrivalDriveGuardAction>
            {
                Inspect(0f, 3.5f, "blackm-arrival-drive-guard-do-passport"),
            });
            Add(0.2f, BlackMArrivalDriveStepKind.Wait, a);
            Say(0.3f, a, DriveLine("blackm-arrival-drive-guard-passport", 2,
                ("surname", shown.Surname),
                ("name", shown.OwnerName),
                ("job", shown.JobTitle),
                ("city", shown.City),
                ("number", shown.PassportNumber)));

            if (passport.HasBureaucraticError && !string.IsNullOrEmpty(passport.ErrorField))
            {
                var field = Loc.TryGetString($"blackm-arrival-drive-checkpoint-field-{passport.ErrorField}", out var f)
                    ? f
                    : passport.ErrorField;

                Add(2.2f, BlackMArrivalDriveStepKind.Sound, a, sound: DriveCheckpointCough);
                Say(0.6f, a, DriveLine("blackm-arrival-drive-guard-error", 2, ("field", field)));
                Say(2.6f, driver, DriveLine("blackm-arrival-drive-guard-error-driver", 3));
                Say(2.6f, a, DriveLine("blackm-arrival-drive-guard-error-ok", 2));
            }
            else
            {
                Say(2.2f, a, DriveLine("blackm-arrival-drive-guard-match", 2));
            }
        }
        else
        {
            Say(2.4f, a, DriveLine("blackm-arrival-drive-guard-nopass", 2));
            Say(2.4f, driver, DriveLine("blackm-arrival-drive-guard-nopass-driver", 2));
            Say(2.4f, a, Loc.GetString("blackm-arrival-drive-guard-questions"));

            var first = _random.Next(1, 6);
            var second = _random.Next(1, 5);
            if (second >= first)
                second++;
            var questions = new[] { first, second };
            for (var i = 0; i < 2; i++)
            {
                var q = questions[i];
                Add(i == 0 ? 2.2f : 0.6f, BlackMArrivalDriveStepKind.Ask, a, Loc.GetString($"blackm-arrival-drive-guard-q-{q}"), q);
                Say(0f, a, DriveLine("blackm-arrival-drive-guard-ack", 4));
                Add(0.4f, BlackMArrivalDriveStepKind.Track, a, actions: new List<BlackMArrivalDriveGuardAction>
                {
                    Inspect(0f, 2.5f, "blackm-arrival-drive-guard-do-notes"),
                });
                Add(0.2f, BlackMArrivalDriveStepKind.Wait, a);
            }
        }

        if (_random.Prob(0.5f))
        {
            var chat = _random.Next(1, 6);
            Say(2.4f, a, Loc.GetString($"blackm-arrival-drive-guard-chat-{chat}-1"));
            Say(2.6f, driver, Loc.GetString($"blackm-arrival-drive-guard-chat-{chat}-2"));
            Say(2.6f, a, Loc.GetString($"blackm-arrival-drive-guard-chat-{chat}-3"));
        }

        Add(0.4f, BlackMArrivalDriveStepKind.Wait, b);

        Say(0.4f, a, Loc.GetString("blackm-arrival-drive-guard-ask-report"));
        Say(2.0f, b, DriveLine("blackm-arrival-drive-guard2-report", 3));

        Say(2.2f, a, DriveLine("blackm-arrival-drive-guard-pass", 3));
        Add(0.6f, BlackMArrivalDriveStepKind.Sound, a, sound: DriveCheckpointWhistle);
        Add(0.5f, BlackMArrivalDriveStepKind.Track, a, actions: new List<BlackMArrivalDriveGuardAction>
        {
            Walk(0f, P(DriveCarSide + 0.6f, 1.4f), state.Guards.Count > a ? state.Guards[a].Home : P(DriveRoadHalf + 1f, 2f)),
        });
        Say(0.8f, b, DriveLine("blackm-arrival-drive-guard2-bye", 4));
        Say(2.0f, driver, DriveLine("blackm-arrival-drive-guard-driver-bye", 4));
        Add(0.2f, BlackMArrivalDriveStepKind.Wait, -1);
        Add(0.8f, BlackMArrivalDriveStepKind.Leave);
    }

    private void OnDriveRiderSpoke(EntityUid uid, BlackMArrivalDriveRiderComponent comp, EntitySpokeEvent args)
    {
        var query = EntityQueryEnumerator<BlackMArrivalDriveStateComponent>();
        while (query.MoveNext(out _, out var state))
        {
            if (state.Rider != uid || !state.AwaitingAnswer)
                continue;

            state.AwaitingAnswer = false;
            state.NextStepAt = _timing.CurTime + TimeSpan.FromSeconds(1.2f);
            return;
        }
    }

    private void StartDriveLeaving(BlackMArrivalDriveStateComponent state, TimeSpan now)
    {
        if (state.Phase >= 2)
            return;

        state.Phase = 2;
        state.PhaseStart = now;
        state.AwaitingAnswer = false;
        state.WaitStarted = null;

        foreach (var guard in state.Guards)
        {
            guard.Actions.Clear();
            guard.ActionReadyAt = null;
            guard.Patrol = false;
            guard.Route.Clear();
            guard.Route.Enqueue(guard.Home);
            guard.Speed = DriveGuardHurrySpeed;
        }
    }

    private bool TryGetDriveGuard(BlackMArrivalDriveStateComponent state, int index, out BlackMArrivalDriveGuard guard)
    {
        guard = default!;
        if (index < 0 || index >= state.Guards.Count)
            return false;

        guard = state.Guards[index];
        return !TerminatingOrDeleted(guard.Uid);
    }

    private static bool DriveGuardIdle(BlackMArrivalDriveGuard guard, TimeSpan now)
    {
        return guard.Route.Count == 0 && guard.Actions.Count == 0 && guard.ActionReadyAt == null && now >= guard.BusyUntil;
    }

    private bool DriveGuardsIdle(BlackMArrivalDriveStateComponent state, int who, TimeSpan now)
    {
        for (var i = 0; i < state.Guards.Count; i++)
        {
            if (who >= 0 && i != who)
                continue;

            var guard = state.Guards[i];
            if (!TerminatingOrDeleted(guard.Uid) && !DriveGuardIdle(guard, now))
                return false;
        }

        return true;
    }

    private void SetGuardLight(BlackMArrivalDriveStateComponent state, bool enabled)
    {
        foreach (var guard in state.Guards)
        {
            if (!guard.Flashlight || TerminatingOrDeleted(guard.Uid) || !_lights.TryGetLight(guard.Uid, out var light))
                continue;

            _lights.SetEnabled(guard.Uid, enabled, light);
        }
    }

    private void UpdateDriveGuards(EntityUid car, BlackMArrivalDriveStateComponent state, TimeSpan now)
    {
        var dt = state.LastGuardTick == TimeSpan.Zero
            ? 0f
            : Math.Clamp((float) (now - state.LastGuardTick).TotalSeconds, 0f, 0.1f);
        state.LastGuardTick = now;

        if (state.Guards.Count == 0 || TerminatingOrDeleted(car))
            return;

        var carPos = Transform(car).LocalPosition;
        var time = (float) now.TotalSeconds;

        foreach (var guard in state.Guards)
        {
            var uid = guard.Uid;
            if (TerminatingOrDeleted(uid))
                continue;

            if (guard.Patrol && guard.Route.Count == 0 && guard.Actions.Count == 0)
            {
                if (guard.NextPatrol == TimeSpan.Zero)
                {
                    guard.NextPatrol = now + TimeSpan.FromSeconds(_random.NextFloat(1.5f, 3.5f));
                }
                else if (now >= guard.NextPatrol)
                {
                    guard.NextPatrol = TimeSpan.Zero;
                    guard.Speed = DriveGuardPatrolSpeed;
                    guard.Route.Enqueue(guard.PatrolToB ? guard.PatrolB : guard.PatrolA);
                    guard.PatrolToB = !guard.PatrolToB;
                }
            }

            UpdateDriveGuardActions(guard, now);

            var pos = Transform(uid).LocalPosition;
            var walking = false;

            if (guard.Route.TryPeek(out var target))
            {
                var delta = target - pos;
                var length = delta.Length();
                var step = guard.Speed * dt;

                if (length <= MathF.Max(step, 0.02f))
                {
                    pos = target;
                    guard.Route.Dequeue();
                }
                else
                {
                    pos += delta / length * step;
                }

                if (length > 0.05f)
                {
                    walking = true;
                    guard.Facing = delta.ToWorldAngle();
                }

                _xform.SetLocalPosition(uid, pos);

                if (walking && dt > 0f && now >= guard.NextFootstep)
                {
                    guard.NextFootstep = now + TimeSpan.FromSeconds(guard.Speed > 2.5f ? 0.3f : 0.45f);
                    _audio.PlayPvs(DriveGuardFootstep, uid, AudioParams.Default.WithVolume(-9f).WithVariation(0.12f));
                }
            }

            Angle angle;
            if (walking)
            {
                angle = guard.Facing;
            }
            else
            {
                var toCar = carPos - pos;
                var look = toCar.LengthSquared() > 0.01f ? toCar.ToWorldAngle() : guard.Facing;
                var busy = now < guard.BusyUntil;

                float offset;
                if (guard.Flashlight && state.Approaching)
                {
                    offset = state.FlashlightCalm || busy
                        ? 0.05f * MathF.Sin(time * 1.3f)
                        : 0.30f * MathF.Sin(time * 2.1f) + 0.08f * MathF.Sin(time * 5.3f);
                }
                else if (busy)
                {
                    offset = 0f;
                }
                else
                {
                    if (now >= guard.NextGlance)
                    {
                        var calm = state.Phase == 1;
                        var roll = _random.NextFloat();
                        if (roll < (calm ? 0.7f : 0.5f))
                            guard.Glance = 0f;
                        else if (roll < 0.88f)
                            guard.Glance = _random.NextFloat(0.5f, 1.1f) * (_random.Prob(0.5f) ? 1f : -1f);
                        else
                            guard.Glance = calm ? 0f : MathF.PI;

                        guard.NextGlance = now + TimeSpan.FromSeconds(_random.NextFloat(1.2f, 3.5f));
                    }

                    offset = guard.Glance;
                }

                angle = look + new Angle(offset);
                guard.Facing = look;
            }

            _xform.SetLocalRotation(uid, angle);

            var visualSpeed = walking && dt > 0f ? guard.Speed : 0f;
            if (TryComp(uid, out WalkBobComponent? bob) && bob.VisualSpeedOverride != visualSpeed)
            {
                bob.VisualSpeedOverride = visualSpeed;
                Dirty(uid, bob);
            }
        }
    }

    private void UpdateDriveGuardActions(BlackMArrivalDriveGuard guard, TimeSpan now)
    {
        if (guard.Route.Count > 0 || now < guard.BusyUntil || guard.Actions.Count == 0)
            return;

        var action = guard.Actions.Peek();
        guard.ActionReadyAt ??= now + TimeSpan.FromSeconds(action.Delay);
        if (now < guard.ActionReadyAt.Value)
            return;

        guard.Actions.Dequeue();
        guard.ActionReadyAt = null;

        switch (action.Kind)
        {
            case BlackMArrivalDriveGuardActionKind.Walk:
                guard.Speed = DriveGuardWalkSpeed;
                foreach (var point in action.Route)
                    guard.Route.Enqueue(point);
                break;

            case BlackMArrivalDriveGuardActionKind.Inspect:
                StartDriveGuardInspect(guard, action.Duration, action.Text, now);
                break;
        }
    }

    private void StartDriveGuardInspect(BlackMArrivalDriveGuard guard, float duration, string popup, TimeSpan now)
    {
        guard.BusyUntil = now + TimeSpan.FromSeconds(duration);

        if (!string.IsNullOrEmpty(popup))
            _popup.PopupEntity(popup, guard.Uid, PopupType.Small);

        var args = new DoAfterArgs(EntityManager, guard.Uid, duration, new BlackMArrivalDriveGuardInspectDoAfterEvent(), guard.Uid)
        {
            BreakOnMove = false,
            BreakOnWeightlessMove = false,
            BreakOnHandChange = false,
            BreakOnDropItem = false,
            NeedHand = false,
            RequireCanInteract = false,
            DistanceThreshold = null,
            BlockDuplicate = false,
            CancelDuplicate = false,
            MultiplyDelay = false,
            Hidden = false,
        };

        _driveDoAfter.TryStartDoAfter(args);
    }

    private bool TryGetRiderPassport(EntityUid rider, out PassportComponent passport)
    {
        passport = default!;

        if (!_inventory.TryGetSlotEntity(rider, DrivePassportSlot, out var slot) || slot == null)
            return false;

        if (!TryComp(slot.Value, out PassportComponent? comp) || !comp.IsBound)
            return false;

        passport = comp;
        return true;
    }

    private void GuardSay(BlackMArrivalDriveStateComponent state, int index, string text)
    {
        if (TryGetDriveGuard(state, index, out var guard))
            GuardSay(guard, text);
    }

    private void GuardSay(BlackMArrivalDriveGuard guard, string text)
    {
        if (TerminatingOrDeleted(guard.Uid) || string.IsNullOrEmpty(text))
            return;

        _chatSystem.TrySendInGameICMessage(guard.Uid, text, InGameICChatType.Speak,
            hideChat: false, nameOverride: guard.Name, ignoreActionBlocker: true);
    }

    private void DriverSayText(EntityUid car, string text)
    {
        if (string.IsNullOrEmpty(text) || TerminatingOrDeleted(car))
            return;

        _chatSystem.TrySendInGameICMessage(car, text, InGameICChatType.Speak,
            hideChat: false, nameOverride: Loc.GetString("blackm-arrival-drive-driver"), ignoreActionBlocker: true);
    }

    private string DriveLine(string key, int variants, params (string, object)[] args)
    {
        return Loc.GetString($"{key}-{_random.Next(1, variants + 1)}", args);
    }
}
