using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Audio;
using Content.Shared._BlackM.MeishoDoto;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.MeishoDoto;

[RegisterComponent]
public sealed partial class DotoUltShakeComponent : Component
{
    public Vector2 Offset;
}

public struct DotoShowRing
{
    public MapId Map;
    public Vector2 Pos;
    public float Age;
    public float Life;
    public float Radius;
    public Color Color;

    public bool Dashed;
}

public enum DotoShowParticleKind : byte
{
    Spark,

    Star,

    Dust,

    Confetti,

    Flash,
}

public struct DotoShowParticle
{
    public MapId Map;
    public Vector2 Pos;
    public Vector2 Vel;
    public float Age;
    public float Life;
    public Color Color;
    public DotoShowParticleKind Kind;

    public float Size;

    public float Gravity;
    public float Drag;
    public float Seed;
}

public sealed class DotoUltSession
{
    public EntityUid Doto;
    public TimeSpan Start;
    public MapId Map;
    public Vector2 Anchor;

    public float Stage = 1f;
    public float T;
    public DotoUltPose Pose;

    public Vector2 Feet;
    public Vector2 PrevFeet;
    public long Fired;
    public int LastBeat = int.MinValue;
    public float DustTimer;
    public float TrailTimer;
    public float PetalTimer;
    public float TwinkleTimer;
    public EntityUid? Puppet;
    public EntityUid? Music;
    public bool Hidden;

    public float Glory;

    public float Beam;
    public Color BeamColor = Color.White;

    public float Marquee;
}

public sealed class DotoUltimateFxSystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IEyeManager _eyeManager = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;
    [Dependency] private readonly SharedContentEyeSystem _eye = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly ContentAudioSystem _contentAudio = default!;
    [Dependency] private readonly SharedPointLightSystem _lights = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    public static readonly Color Gold = Color.FromHex("#FFD35A");
    public static readonly Color PaleGold = Color.FromHex("#FFF1B8");
    public static readonly Color DotoBlue = Color.FromHex("#5B7CFF");
    public static readonly Color Pink = Color.FromHex("#FFB7D0");
    public static readonly Color Lilac = Color.FromHex("#C9A2FF");

    private static readonly Color[] SectionColors =
    {
        PaleGold, Gold, DotoBlue, Pink, Gold, Lilac, Pink, PaleGold, Gold, PaleGold,
    };

    public const float FeetY = -0.44f;
    private const float SpriteBaseY = 0.5f;
    private const float FeetToCenter = SpriteBaseY - FeetY;

    public const string PuppetProto = "DotoShowPuppet";
    private static readonly Color DustColor = Color.FromHex("#D9C9A8");
    private static readonly Color[] NoteColors = { DotoBlue, Pink, Gold };
    private static readonly Color[] ConfettiColors = { Gold, Pink, DotoBlue, Lilac, PaleGold };
    private const int MaxParticles = 700;

    private const float RumbleAmp = 0.05f;
    private const float JoltAmp = 0.3f;

    private readonly Dictionary<EntityUid, DotoUltSession> _sessions = new();
    private readonly List<EntityUid> _toRemove = new();
    private readonly HashSet<EntityUid> _seen = new();
    public readonly List<DotoShowRing> Rings = new();
    public readonly List<DotoShowParticle> Particles = new();
    public IReadOnlyCollection<DotoUltSession> Sessions => _sessions.Values;
    public float Time => _time;

    private DotoShowOverlay _overlay = default!;

    private EntityUid? _shaken;
    private float _jolt;
    private float _rumble;
    private float _time;
    private int _seed;

    private Vector2 _up = Vector2.UnitY;

    public override void Initialize()
    {
        base.Initialize();
        _seed = _random.Next(1000);
        _overlay = new DotoShowOverlay(this);
        _overlays.AddOverlay(_overlay);
        SubscribeLocalEvent<DotoUltShakeComponent, GetEyeOffsetEvent>(OnGetEyeOffset);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        foreach (var s in _sessions.Values)
            EndSession(s, false);
        _sessions.Clear();
        Particles.Clear();
        Rings.Clear();
        StopShake();
    }

    private void OnGetEyeOffset(Entity<DotoUltShakeComponent> ent, ref GetEyeOffsetEvent args)
    {
        args.Offset += ent.Comp.Offset;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _time += frameTime;
        _up = (-_eyeManager.CurrentEye.Rotation).RotateVec(Vector2.UnitY);
        var now = _timing.CurTime;
        _seen.Clear();

        var query = EntityQueryEnumerator<DotoVisualsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.LastUltimate == TimeSpan.Zero)
                continue;

            _sessions.TryGetValue(uid, out var s);
            if (s == null || s.Start != comp.LastUltimate)
            {
                if (s != null)
                {
                    EndSession(s, false);
                    _sessions.Remove(uid);
                }

                var elapsed = DotoUlt.Elapsed(comp, now);

                if (comp.UltimateEnd != TimeSpan.Zero || elapsed >= DotoUlt.Total - 0.5f || elapsed < -1f)
                    continue;

                s = StartSession(uid, comp, xform, elapsed);
                _sessions[uid] = s;
            }

            _seen.Add(uid);

            var t = DotoUlt.Elapsed(comp, now);
            if (comp.UltimateEnd != TimeSpan.Zero || t >= DotoUlt.Total)
            {
                var cancelled = comp.UltimateEnd != TimeSpan.Zero
                                && (comp.UltimateEnd - comp.LastUltimate).TotalSeconds < DotoUlt.Total - 0.6;
                if (cancelled)
                    Poof(s);
                _toRemove.Add(uid);
                continue;
            }

            UpdateSession(s, xform, t, frameTime);
        }

        foreach (var (uid, _) in _sessions)
        {
            if (!_seen.Contains(uid) && !_toRemove.Contains(uid))
                _toRemove.Add(uid);
        }

        foreach (var uid in _toRemove)
        {
            if (_sessions.TryGetValue(uid, out var s))
                EndSession(s, true);
            _sessions.Remove(uid);
        }
        _toRemove.Clear();

        UpdateFx(frameTime);
        UpdateShake(frameTime);
    }

    #region Сессия

    private DotoUltSession StartSession(EntityUid uid, DotoVisualsComponent comp, TransformComponent xform, float elapsed)
    {
        var pos = _xform.GetWorldPosition(xform);
        var s = new DotoUltSession
        {
            Doto = uid,
            Start = comp.LastUltimate,
            Map = xform.MapID,
            Anchor = pos,
            T = elapsed,
            Feet = pos + _up * FeetY,
        };
        s.PrevFeet = s.Feet;
        s.Stage = MeasureStage(s.Map, pos, uid);
        s.LastBeat = DotoUlt.BeatIndex(elapsed);

        foreach (var (id, time) in OneShots)
        {
            if (elapsed > time + 0.2f)
                s.Fired |= 1L << id;
        }

        var audioParams = AudioParams.Default
            .WithVolume(-1f)
            .WithMaxDistance(22f)
            .WithReferenceDistance(7f);
        if (elapsed > 0.15f)
            audioParams = audioParams.WithPlayOffset(elapsed);
        s.Music = _audio.PlayEntity(comp.UltMusic, Filter.Local(), uid, false, audioParams)?.Entity;

        var puppet = Spawn(PuppetProto, new MapCoordinates(pos, s.Map));
        s.Puppet = puppet;
        var pl = _lights.EnsureLight(puppet);
        _lights.SetColor(puppet, PaleGold, pl);
        _lights.SetRadius(puppet, 2.5f, pl);
        _lights.SetEnergy(puppet, 0f, pl);

        HideReal(s, true);
        return s;
    }

    private void EndSession(DotoUltSession s, bool fadeMusic)
    {
        if (s.Music is { } music && Exists(music))
        {
            if (fadeMusic)
                _contentAudio.FadeOut(music, null, 1.2f);
            else
                _audio.Stop(music);
        }
        s.Music = null;

        if (s.Puppet is { } puppet && !TerminatingOrDeleted(puppet))
            QueueDel(puppet);
        s.Puppet = null;

        HideReal(s, false);
    }

    private void HideReal(DotoUltSession s, bool hide)
    {
        if (s.Hidden == hide || TerminatingOrDeleted(s.Doto) || !TryComp<SpriteComponent>(s.Doto, out var sprite))
            return;

        s.Hidden = hide;
        _sprite.SetVisible((s.Doto, sprite), !hide);
    }

    private float MeasureStage(MapId map, Vector2 pos, EntityUid doto)
    {
        const float probe = 2.2f;
        var free = probe;
        for (var i = 0; i < 8; i++)
        {
            var dir = Ring(i, 8, 1f);
            var ray = new CollisionRay(pos, dir, (int) CollisionGroup.Impassable);
            foreach (var hit in _physics.IntersectRay(map, ray, probe, doto, returnOnFirstHit: false))
            {
                if (hit.HitEntity == doto)
                    continue;
                free = MathF.Min(free, hit.Distance);
            }
        }

        return Math.Clamp((free - 0.45f) / DotoUlt.RunRadius, 0.35f, 1f);
    }

    private void UpdateSession(DotoUltSession s, TransformComponent xform, float t, float dt)
    {
        s.T = t;
        s.Map = xform.MapID;

        var real = _xform.GetWorldPosition(xform);
        if ((real - s.Anchor).LengthSquared() > 0.0025f)
            s.Anchor = real;

        s.Pose = DotoUlt.Sample(t);
        s.PrevFeet = s.Feet;
        var ground = s.Anchor + s.Pose.Offset * s.Stage;
        s.Feet = ground + _up * FeetY;

        HideReal(s, true);
        UpdatePuppet(s, ground);
        UpdateLook(s, t, dt);
        FireOneShots(s);
        Emit(s, dt);
    }

    private void UpdatePuppet(DotoUltSession s, Vector2 ground)
    {
        var pose = s.Pose;

        if (s.Puppet is not { } puppet || TerminatingOrDeleted(puppet) || !TryComp(puppet, out SpriteComponent? sprite))
            return;

        _xform.SetWorldPosition(puppet, ground);

        var facing = pose.Facing switch
        {
            DotoUltFacing.North => Direction.North,
            DotoUltFacing.East => Direction.East,
            DotoUltFacing.West => Direction.West,
            _ => Direction.South,
        };
        _xform.SetWorldRotation(puppet, facing.ToAngle() - _eyeManager.CurrentEye.Rotation);

        var state = _sprite.LayerGetRsiState((puppet, sprite), 0);
        if (state.Name != pose.State)
        {
            _sprite.LayerSetRsiState((puppet, sprite), 0, pose.State);
            _sprite.LayerSetAnimationTime((puppet, sprite), 0, MathF.Max(0f, s.T - pose.StateStart));
        }

        _sprite.SetScale((puppet, sprite), pose.Scale);

        var jitter = Vector2.Zero;
        if (pose.State == "doto_ult_charge")
            jitter = new Vector2(Noise(_time * 40f, 3), Noise(_time * 40f, 11) * 0.4f) * 0.025f;
        _sprite.SetOffset((puppet, sprite), new Vector2(0f, FeetY + pose.Height + FeetToCenter * pose.Scale.Y) + jitter);
    }

    private void UpdateLook(DotoUltSession s, float t, float dt)
    {
        var target = SectionColors[Math.Clamp(s.Pose.Section, 0, SectionColors.Length - 1)];
        var k = MathF.Min(1f, dt * 6f);
        s.BeamColor = Color.InterpolateBetween(s.BeamColor, target, k);

        var fadeIn = Math.Clamp((t - DotoUlt.Burst + 0.1f) / 0.25f, 0f, 1f);
        var fadeOut = 1f - Math.Clamp((t - (DotoUlt.Total - 1.1f)) / 1.1f, 0f, 1f);
        var pulse = 1f - DotoUlt.BeatPhase(t);
        s.Beam = fadeIn * fadeOut * (0.8f + 0.2f * pulse * pulse);
        if (t < DotoUlt.Burst)
            s.Beam = 0.25f * Math.Clamp(t / DotoUlt.Burst, 0f, 1f);
        s.Marquee = fadeIn * fadeOut;

        var glory = 0f;
        if (t >= DotoUlt.CrouchStart && t < DotoUlt.FinaleLand)
            glory = 0.4f + 0.6f * Math.Clamp((t - DotoUlt.CrouchStart) / (DotoUlt.JumpPeak - DotoUlt.CrouchStart), 0f, 1f);
        else if (t >= DotoUlt.FinaleLand)
            glory = 1f - Math.Clamp((t - DotoUlt.FinaleLand) / 1.6f, 0f, 1f) * 0.75f;
        s.Glory = glory * fadeOut;

        if (s.Puppet is not { } puppet || !TryComp<PointLightComponent>(puppet, out var pl))
            return;

        var flash = 0f;
        if (t >= DotoUlt.Burst)
            flash = MathF.Max(flash, 1f - (t - DotoUlt.Burst) / 0.4f);
        if (t >= DotoUlt.FinaleLand)
            flash = MathF.Max(flash, 1f - (t - DotoUlt.FinaleLand) / 0.6f);
        flash = MathF.Max(0f, flash);

        _lights.SetColor(puppet, Color.InterpolateBetween(s.BeamColor, Color.White, flash * 0.6f), pl);
        _lights.SetRadius(puppet, 2.2f + 0.4f * pulse + 3f * flash + 1.2f * s.Glory, pl);
        _lights.SetEnergy(puppet, (0.9f + 0.4f * pulse * s.Beam + 3.5f * flash + 1f * s.Glory) * MathF.Max(0.2f, fadeOut), pl);
    }

    private void Poof(DotoUltSession s)
    {
        DustPuff(s, s.Feet, 7, 0f);
        Star(s, Chest(s) + RandomRing(0f, 0.2f), PaleGold, 2f);
    }

    #endregion

    #region Хореография эффектов

    private static readonly (int Id, float Time)[] OneShots =
    {
        (0, 0.05f),
        (1, DotoUlt.Burst),
        (2, DotoUlt.PointPose),
        (3, DotoUlt.LeapLand),
        (4, DotoUlt.TwirlStart),
        (5, DotoUlt.CrouchStart),
        (6, DotoUlt.JumpStart),
        (7, DotoUlt.JumpPeak - 0.18f),
        (8, DotoUlt.JumpPeak),
        (9, DotoUlt.JumpPeak + 0.16f),
        (10, DotoUlt.FinaleLand),
        (11, DotoUlt.VictoryStart),
        (12, DotoUlt.BowStart),
    };

    private bool Once(DotoUltSession s, int id, float time)
    {
        if (s.T < time || (s.Fired & (1L << id)) != 0)
            return false;
        s.Fired |= 1L << id;
        return true;
    }

    private Vector2 Chest(DotoUltSession s)
    {
        return s.Feet + _up * (0.55f + s.Pose.Height);
    }

    private Vector2 Up(float y) => _up * y;

    private void FireOneShots(DotoUltSession s)
    {
        var chest = Chest(s);

        if (Once(s, 0, 0.05f))
        {
            for (var i = 0; i < 4; i++)
                Star(s, chest + Ring(i, 4, 0.7f) + RandomRing(0f, 0.1f), i % 2 == 0 ? PaleGold : Pink, 3f);
            _rumble = MathF.Max(_rumble, 0.2f * Proximity(s));
        }

        if (Once(s, 1, DotoUlt.Burst))
        {
            Flash(s, chest, 0.8f, 0.35f, PaleGold);
            Sparks(s, chest, 18, 1.8f, 2.8f, 0.5f, Gold, PaleGold);
            for (var i = 0; i < 3; i++)
                Rise(s, chest + Side(-0.55f + 0.55f * i) + Up(0.25f + 0.15f * (i % 2)), NoteColors[i]);
            AddRing(s, s.Feet, 1.6f, 0.45f, PaleGold, false);
            AddRing(s, s.Feet, 2.4f, 0.7f, Gold, true);
            Jolt(s, 0.55f);
        }

        if (Once(s, 2, DotoUlt.PointPose))
        {
            for (var i = 0; i < 3; i++)
                Star(s, chest + Side(0.35f + 0.22f * i) + Up(0.25f * i), PaleGold, 3f);
        }

        if (Once(s, 3, DotoUlt.LeapLand))
        {
            DustPuff(s, s.Feet + Side(-0.3f), 4, -1f);
            DustPuff(s, s.Feet + Side(0.3f), 4, 1f);
            Sparks(s, s.Feet + Up(0.05f), 10, 0.9f, 1.4f, 0.35f, PaleGold, Gold, 0f, 4f, 0.45f);
            AddRing(s, s.Feet, 1.3f, 0.4f, PaleGold, false);
            Jolt(s, 0.4f);
        }

        if (Once(s, 4, DotoUlt.TwirlStart))
        {
            Sparks(s, chest, 12, 0.8f, 1.3f, 0.6f, Pink, Lilac);
            for (var i = 0; i < 3; i++)
                Star(s, chest + Ring(i, 3, 0.55f), Pink, 2f);
        }

        if (Once(s, 5, DotoUlt.CrouchStart))
        {
            Converge(s, chest, 18, 0.6f, Gold, PaleGold);
            _rumble = MathF.Max(_rumble, 0.6f * Proximity(s));
        }

        if (Once(s, 6, DotoUlt.JumpStart))
        {
            for (var i = 0; i < 4; i++)
                DustPuff(s, s.Feet + Side(-0.45f + 0.3f * i), 3, i < 2 ? -1f : 1f);
            Sparks(s, s.Feet + Up(0.05f), 12, 1.0f, 1.6f, 0.35f, Color.White, PaleGold, 0f, 4f, 0.45f);
            AddRing(s, s.Feet, 1.1f, 0.3f, Color.White, false);
            Jolt(s, 0.5f);
        }

        var sky = s.Anchor + Up(FeetY + DotoUlt.JumpHeight + 0.9f - 0.375f);
        if (Once(s, 7, DotoUlt.JumpPeak - 0.18f))
            Firework(s, sky, Gold);
        if (Once(s, 8, DotoUlt.JumpPeak))
            Firework(s, sky + Side(-1.3f * s.Stage) - Up(0.35f), Pink);
        if (Once(s, 9, DotoUlt.JumpPeak + 0.16f))
            Firework(s, sky + Side(1.3f * s.Stage) - Up(0.2f), DotoBlue);

        if (Once(s, 10, DotoUlt.FinaleLand))
        {
            var c = Chest(s);
            Flash(s, c, 1.4f, 0.45f, PaleGold);
            Sparks(s, c, 28, 2.2f, 3.4f, 0.7f, Gold, Pink, 1.0f, 2.2f);
            Sparks(s, s.Feet + Up(0.05f), 16, 1.4f, 2.2f, 0.4f, PaleGold, Color.White, 0f, 4f, 0.45f);
            for (var i = 0; i < 8; i++)
            {
                var r = Ring(i, 8, 0.55f);
                DustPuff(s, s.Feet + Side(r.X) + Up(r.Y * 0.45f), 2, MathF.Sign(r.X));
            }
            ConfettiBurst(s, s.Feet + Up(1.2f), 44, 1.2f);
            for (var i = 0; i < 6; i++)
                Star(s, c + Ring(i, 6, 0.9f) + RandomRing(0f, 0.15f), i % 2 == 0 ? Gold : PaleGold, 3f, 0.6f);
            AddRing(s, s.Feet, 3.2f, 0.55f, Color.White, false);
            AddRing(s, s.Feet, 4.2f, 0.85f, Gold, false);
            AddRing(s, s.Feet, 5.2f, 1.2f, Pink, true);
            Jolt(s, 1.15f);
        }

        if (Once(s, 11, DotoUlt.VictoryStart))
        {
            Rise(s, chest + Side(-0.4f) + Up(0.3f), Pink);
            Rise(s, chest + Side(0.4f) + Up(0.4f), Pink);
            Star(s, chest + Up(0.5f), PaleGold, 3f);
        }

        if (Once(s, 12, DotoUlt.BowStart))
        {
            for (var i = 0; i < 18; i++)
            {
                var pos = s.Feet + Side(Rnd(-1.6f, 1.6f) * s.Stage) + Up(Rnd(1.2f, 2.4f));
                Confetti(s, pos, i % 3 == 0 ? PaleGold : i % 3 == 1 ? Pink : Lilac, Screen(Rnd(-0.3f, 0.3f), 0f));
            }
            Star(s, chest + Up(0.3f), Pink, 3f);
        }
    }

    private void Emit(DotoUltSession s, float dt)
    {
        var t = s.T;
        var section = s.Pose.Section;
        var chest = Chest(s);

        var beat = DotoUlt.BeatIndex(t);
        if (beat != s.LastBeat)
        {
            s.LastBeat = beat;
            OnBeat(s, beat, section, chest);
        }

        switch (section)
        {
            case 3:
                if (t < DotoUlt.RunEnd)
                {
                    if (Every(ref s.DustTimer, dt, 0.13f))
                        DustPuff(s, s.Feet + RandomRing(0f, 0.08f), 1, 0f);
                    if (Every(ref s.TrailTimer, dt, 0.03f))
                        Trail(s, DotoBlue);
                }
                else if (Every(ref s.TrailTimer, dt, 0.03f))
                {
                    Trail(s, PaleGold);
                }
                break;

            case 5:
                if (Every(ref s.TrailTimer, dt, 0.035f))
                    Trail(s, Pink);
                if (Every(ref s.PetalTimer, dt, DotoUlt.Beat * 0.5f))
                    Confetti(s, chest + RandomRing(0.2f, 0.55f), _random.Prob(0.5f) ? Pink : Lilac, Screen(Rnd(-0.4f, 0.4f), Rnd(0.2f, 0.5f)));
                break;

            case 7:
                if (t >= DotoUlt.CrouchStart && t < DotoUlt.JumpStart)
                {
                    var k = (t - DotoUlt.CrouchStart) / (DotoUlt.JumpStart - DotoUlt.CrouchStart);
                    _rumble = MathF.Max(_rumble, (0.4f + 0.6f * k) * Proximity(s));
                    if (Every(ref s.TwinkleTimer, dt, 0.09f))
                        Star(s, chest + RandomRing(0.5f, 0.9f), _random.Prob(0.5f) ? PaleGold : Pink, 2f);
                }
                else if (t >= DotoUlt.JumpStart && Every(ref s.TrailTimer, dt, 0.025f))
                {
                    Trail(s, Gold);
                }
                break;

            case 8:
                if (Every(ref s.TwinkleTimer, dt, 0.16f))
                    Star(s, chest + RandomRing(0.4f, 0.8f), PaleGold, 2f);
                break;
        }
    }

    private void OnBeat(DotoUltSession s, int beat, int section, Vector2 chest)
    {
        var note = NoteColors[(beat % 3 + 3) % 3];
        switch (section)
        {
            case 2:
                Rise(s, chest + Side(Rnd(-0.5f, 0.5f)) + Up(0.3f), note);
                AddRing(s, s.Feet, 0.9f, 0.35f, s.BeamColor, true);
                break;
            case 4:
                Rise(s, chest + Side(Rnd(-0.55f, 0.55f)) + Up(0.25f), note);
                if (beat % 2 == 0)
                    Rise(s, chest + Side(Rnd(-0.3f, 0.3f)) + Up(0.5f), Pink);
                AddRing(s, s.Feet, 1.0f, 0.38f, Pink, true);
                break;
            case 5:
                Star(s, chest + Side(-0.45f) + Up(0.25f), PaleGold, 3f);
                Star(s, chest + Side(0.45f) + Up(0.25f), Pink, 3f);
                if (beat % 4 == 0)
                    Rise(s, chest + Up(0.55f), Gold);
                AddRing(s, s.Feet, 1.1f, 0.4f, Gold, true);
                break;
            case 6:
                DustPuff(s, s.Feet + Side(-0.2f), 2, -1f);
                DustPuff(s, s.Feet + Side(0.2f), 2, 1f);
                if (beat % 2 == 1)
                    Sparks(s, chest + Side(Rnd(-0.3f, 0.3f)) + Up(0.3f), 6, 0.6f, 1.0f, 0.4f, Gold, PaleGold);
                AddRing(s, s.Feet, 1.2f, 0.35f, PaleGold, false);
                _jolt = MathF.Max(_jolt, 0.18f * Proximity(s));
                break;
            case 3:
                if (beat % 2 == 0 && s.T < DotoUlt.RunEnd)
                    Rise(s, chest + Up(0.3f), NoteColors[(beat / 2 % 3 + 3) % 3]);
                break;
        }
    }

    private static bool Every(ref float acc, float dt, float interval)
    {
        acc += dt;
        if (acc < interval)
            return false;
        acc = MathF.Min(acc - interval, interval);
        return true;
    }

    #endregion

    #region Частицы (рисуются кодом в оверлее)

    private Vector2 Side(float x) => new Vector2(_up.Y, -_up.X) * x;

    private Vector2 Screen(float x, float y) => Side(x) + _up * y;

    private void Add(DotoUltSession s, DotoShowParticleKind kind, Vector2 pos, Vector2 vel, float life, Color color,
        float size = 1f, float gravity = 0f, float drag = 0f)
    {
        if (Particles.Count >= MaxParticles)
            Particles.RemoveAt(0);
        Particles.Add(new DotoShowParticle
        {
            Map = s.Map,
            Pos = pos,
            Vel = vel,
            Life = life,
            Color = color,
            Kind = kind,
            Size = size,
            Gravity = gravity,
            Drag = drag,
            Seed = _random.NextFloat(),
        });
    }

    private void Star(DotoUltSession s, Vector2 pos, Color color, float size = 2f, float life = 0.45f)
    {
        Add(s, DotoShowParticleKind.Star, pos, Vector2.Zero, life * Rnd(0.85f, 1.15f), color, size);
    }

    private void Rise(DotoUltSession s, Vector2 pos, Color color)
    {
        Add(s, DotoShowParticleKind.Star, pos, Screen(Rnd(-0.12f, 0.12f), Rnd(0.55f, 0.8f)),
            Rnd(0.8f, 1.1f), color, 2f, 0f, 1.2f);
    }

    private void DustPuff(DotoUltSession s, Vector2 pos, int n, float dirX)
    {
        for (var i = 0; i < n; i++)
        {
            var vx = dirX == 0f ? Rnd(-0.35f, 0.35f) : dirX * Rnd(0.3f, 0.8f);
            Add(s, DotoShowParticleKind.Dust, pos + RandomRing(0f, 0.06f), Screen(vx, Rnd(0.05f, 0.3f)),
                Rnd(0.35f, 0.55f), DustColor, Rnd(2f, 3.5f), 0f, 3f);
        }
    }

    private void Sparks(DotoUltSession s, Vector2 pos, int n, float speedMin, float speedMax, float life,
        Color a, Color b, float gravity = 0f, float drag = 2.5f, float squash = 1f)
    {
        for (var i = 0; i < n; i++)
        {
            var ang = MathF.Tau * i / n + Rnd(-0.2f, 0.2f);
            var vel = Screen(MathF.Cos(ang), MathF.Sin(ang) * squash) * Rnd(speedMin, speedMax);
            Add(s, DotoShowParticleKind.Spark, pos, vel, life * Rnd(0.8f, 1.15f), i % 2 == 0 ? a : b, 1f, gravity, drag);
        }
    }

    private void Flash(DotoUltSession s, Vector2 pos, float radius, float life, Color color)
    {
        Add(s, DotoShowParticleKind.Flash, pos, Vector2.Zero, life, color, radius);
    }

    private void Converge(DotoUltSession s, Vector2 center, int n, float life, Color a, Color b)
    {
        for (var i = 0; i < n; i++)
        {
            var ang = MathF.Tau * i / n + Rnd(-0.15f, 0.15f);
            var off = Screen(MathF.Cos(ang), MathF.Sin(ang)) * Rnd(0.9f, 1.3f);
            var l = life * Rnd(0.85f, 1f);
            Add(s, DotoShowParticleKind.Spark, center + off, -off / l, l, i % 2 == 0 ? a : b);
        }
    }

    private void Firework(DotoUltSession s, Vector2 pos, Color color)
    {
        Flash(s, pos, 0.4f, 0.25f, color);
        Sparks(s, pos, 24, 1.4f, 2.2f, 0.95f, color, PaleGold, 1.1f, 2.0f);
        for (var i = 0; i < 3; i++)
            Star(s, pos + RandomRing(0.3f, 0.7f), PaleGold, 2f, 0.5f);
    }

    private void Confetti(DotoUltSession s, Vector2 pos, Color color, Vector2 vel)
    {
        Add(s, DotoShowParticleKind.Confetti, pos, vel, Rnd(1.3f, 1.9f), color, 1f, 0.9f, 1.8f);
    }

    private void ConfettiBurst(DotoUltSession s, Vector2 pos, int n, float spread)
    {
        for (var i = 0; i < n; i++)
        {
            var vel = Screen(Rnd(-1f, 1f) * spread * 1.6f, Rnd(0.6f, 2.2f));
            Add(s, DotoShowParticleKind.Confetti, pos + RandomRing(0f, 0.2f), vel, Rnd(1.5f, 2.1f),
                ConfettiColors[i % ConfettiColors.Length], 1f, 1.6f, 1.6f);
        }
    }

    private void Trail(DotoUltSession s, Color color)
    {
        Add(s, DotoShowParticleKind.Spark, Chest(s) + RandomRing(0f, 0.16f) + Up(Rnd(-0.35f, 0.15f)),
            Up(Rnd(0.05f, 0.25f)), Rnd(0.25f, 0.4f), color, 1f, 0f, 1f);
    }

    private void AddRing(DotoUltSession s, Vector2 pos, float radius, float life, Color color, bool dashed)
    {
        if (Rings.Count > 48)
            Rings.RemoveAt(0);
        Rings.Add(new DotoShowRing
        {
            Map = s.Map, Pos = pos, Radius = radius * MathF.Max(0.6f, s.Stage), Life = life, Color = color, Dashed = dashed,
        });
    }

    private void UpdateFx(float dt)
    {
        for (var i = Particles.Count - 1; i >= 0; i--)
        {
            var p = Particles[i];
            p.Age += dt;
            if (p.Age >= p.Life)
            {
                Particles.RemoveAt(i);
                continue;
            }

            p.Vel -= _up * (p.Gravity * dt);
            if (p.Drag > 0f)
                p.Vel *= MathF.Max(0f, 1f - p.Drag * dt);
            p.Pos += p.Vel * dt;
            Particles[i] = p;
        }

        for (var i = Rings.Count - 1; i >= 0; i--)
        {
            var r = Rings[i];
            r.Age += dt;
            if (r.Age >= r.Life)
            {
                Rings.RemoveAt(i);
                continue;
            }
            Rings[i] = r;
        }
    }

    private float Rnd(float min, float max)
    {
        return _random.NextFloat(min, max);
    }

    private Vector2 RandomRing(float min, float max)
    {
        var a = _random.NextFloat(0f, MathF.Tau);
        return new Vector2(MathF.Cos(a), MathF.Sin(a)) * _random.NextFloat(min, max);
    }

    private static Vector2 Ring(int i, int n, float r)
    {
        var a = MathF.Tau * i / n;
        return new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
    }

    #endregion

    #region Тряска

    private float Proximity(DotoUltSession s)
    {
        if (_player.LocalEntity is not { } local)
            return 0f;
        if (local == s.Doto)
            return 1f;
        if (!TryComp(local, out TransformComponent? xform) || xform.MapID != s.Map)
            return 0f;

        var d = (_xform.GetWorldPosition(xform) - s.Anchor).Length();
        return Math.Clamp(1f - (d - 6f) / 8f, 0f, 1f);
    }

    private void Jolt(DotoUltSession s, float strength)
    {
        var near = Proximity(s);
        if (near <= 0f)
            return;
        _jolt = MathF.Max(_jolt, strength * near);
    }

    private void UpdateShake(float dt)
    {
        _jolt = MathF.Max(0f, _jolt - dt * 2.4f);
        _rumble = MathF.Max(0f, _rumble - dt * 1.5f);

        var local = _player.LocalEntity;
        if (local == null || _jolt <= 0.001f && _rumble <= 0.001f)
        {
            StopShake();
            return;
        }

        if (_shaken != local)
        {
            StopShake();
            _shaken = local;
        }

        var comp = EnsureComp<DotoUltShakeComponent>(local.Value);
        var scale = _cfg.GetCVar(CCVars.ScreenShakeIntensity);
        var amp = _rumble * RumbleAmp + _jolt * _jolt * JoltAmp;
        var freq = 14f + 12f * _jolt;
        comp.Offset = new Vector2(Noise(_time * freq, _seed), Noise(_time * freq, _seed + 7)) * amp * scale;
        UpdateEye(local.Value);
    }

    private void StopShake()
    {
        if (_shaken is not { } uid)
            return;

        _shaken = null;
        if (TerminatingOrDeleted(uid))
            return;

        RemComp<DotoUltShakeComponent>(uid);
        UpdateEye(uid);
    }

    private void UpdateEye(EntityUid uid)
    {
        if (TryComp(uid, out EyeComponent? eye))
            _eye.UpdateEyeOffset((uid, eye));
    }

    public static float Noise(float x, int seed)
    {
        var i = (int) MathF.Floor(x);
        var f = x - i;
        var u = f * f * (3f - 2f * f);
        return Hash(i, seed) + (Hash(i + 1, seed) - Hash(i, seed)) * u;
    }

    public static float Hash(int i, int seed)
    {
        unchecked
        {
            var h = (uint) (i * 374761393 + seed * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0xFFFF) / 32767.5f - 1f;
        }
    }

    #endregion
}
