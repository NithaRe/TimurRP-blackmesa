using System.Numerics;
using Content.Shared._BlackM.MeishoDoto;
using Content.Shared.Buckle.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Server._BlackM.MeishoDoto;

public sealed partial class DotoSystem
{
    [Dependency] private readonly PullingSystem _pulling = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;

    private static readonly SoundSpecifier LiftSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");
    private static readonly SoundSpecifier ThudSound = new SoundPathSpecifier("/Audio/Effects/hit_kick.ogg");

    private void InitializeInteractions()
    {
        SubscribeLocalEvent<DotoVisualsComponent, DotoLiftActionEvent>(OnLift);
        SubscribeLocalEvent<DotoVisualsComponent, DotoSwingActionEvent>(OnSwing);
        SubscribeLocalEvent<DotoVisualsComponent, DotoFlopActionEvent>(OnFlop);
        SubscribeLocalEvent<DotoVisualsComponent, DotoTossActionEvent>(OnToss);
        SubscribeLocalEvent<DotoVisualsComponent, DotoLeapActionEvent>(OnLeap);

        SubscribeLocalEvent<DotoHurledComponent, ThrowDoHitEvent>(OnHurledHit);
        SubscribeLocalEvent<DotoHurledComponent, StopThrowEvent>(OnHurledLand);
        SubscribeLocalEvent<DotoTossedComponent, MoveInputEvent>(OnStruggle);
    }

    #region Общие помощники

    private bool CanAct(EntityUid uid, DotoVisualsComponent comp)
    {
        return _mobState.IsAlive(uid)
               && !HasComp<KnockedDownComponent>(uid)
               && !comp.Charging
               && !comp.Flopping
               && comp.LeapEnd == TimeSpan.Zero
               && !HasComp<DotoTossedComponent>(uid)
               && !DotoUlt.Locked(comp, Timing.CurTime);
    }

    private DotoTossedComponent SetFx(EntityUid target, DotoTossMode mode, TimeSpan duration,
        float height = 1f, int bounces = 1, EntityUid? holder = null)
    {
        var fx = EnsureComp<DotoTossedComponent>(target);
        fx.Mode = mode;
        fx.Start = Timing.CurTime;
        fx.Duration = duration;
        fx.Height = height;
        fx.Bounces = Math.Max(1, bounces);
        fx.Holder = holder;
        Dirty(target, fx);
        Blocker.UpdateCanMove(target);
        return fx;
    }

    private void ClearFx(EntityUid target)
    {
        if (HasComp<DotoTossedComponent>(target))
            RemComp<DotoTossedComponent>(target);
    }

    private Vector2 Facing(EntityUid uid)
    {
        var v = _transform.GetWorldRotation(uid).ToWorldVec();
        return v.LengthSquared() < 0.01f ? new Vector2(0, -1) : Vector2.Normalize(v);
    }

    private void Knock(EntityUid target, TimeSpan time)
    {
        _stun.TryKnockdown(target, time, true, drop: true);
    }

    #endregion

    #region Поднять / Швырнуть

    private void OnLift(Entity<DotoVisualsComponent> ent, ref DotoLiftActionEvent args)
    {
        var (uid, comp) = ent;
        if (args.Handled)
            return;

        if (comp.Carrying != null)
        {
            if (comp.SwingEnd != TimeSpan.Zero)
                return;

            args.Handled = true;
            var target = _transform.ToMapCoordinates(args.Target).Position;
            var dir = target - _transform.GetWorldPosition(uid);
            Say(uid, $"doto-throw-line-{_random.Next(1, 4)}");
            Hurl(uid, comp, dir, Math.Clamp(dir.Length(), 1.5f, comp.HurlDistance), comp.HurlSpeed);
            return;
        }

        if (!CanAct(uid, comp))
            return;

        var victim = FindLiftTarget(uid, comp, args.Target);
        if (victim == null)
        {
            _popup.PopupEntity(Loc.GetString("doto-lift-fail"), uid, uid);
            return;
        }

        if (TryComp<PhysicsComponent>(victim, out var phys) && phys.Mass > comp.MaxLiftMass)
        {
            _popup.PopupEntity(Loc.GetString("doto-lift-heavy", ("doto", uid), ("target", victim.Value)), uid, PopupType.Medium);
            comp.LastFluster = Timing.CurTime;
            Dirty(uid, comp);
            args.Handled = true;
            return;
        }

        args.Handled = true;
        StartCarry(uid, comp, victim.Value);
    }

    private EntityUid? FindLiftTarget(EntityUid uid, DotoVisualsComponent comp, EntityCoordinates click)
    {
        var clickPos = _transform.ToMapCoordinates(click);
        var myPos = _transform.GetMapCoordinates(uid);
        if (clickPos.MapId != myPos.MapId)
            return null;

        EntityUid? best = null;
        var bestDist = float.MaxValue;
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(clickPos, comp.LiftPickRadius))
        {
            var target = mob.Owner;
            if (target == uid || HasComp<DotoTossedComponent>(target))
                continue;
            if (TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled)
                continue;

            var xform = Transform(target);
            if (xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid)
                continue;

            var tPos = _transform.GetWorldPosition(target);
            if ((tPos - myPos.Position).Length() > comp.LiftRange)
                continue;

            var d = (tPos - clickPos.Position).LengthSquared();
            if (d < bestDist)
            {
                bestDist = d;
                best = target;
            }
        }

        return best;
    }

    private void StartCarry(EntityUid uid, DotoVisualsComponent comp, EntityUid victim)
    {
        var now = Timing.CurTime;

        if (TryComp<PullableComponent>(victim, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(victim, pullable);

        Knock(victim, comp.HoldMax + TimeSpan.FromSeconds(2));

        var dotoXform = Transform(uid);
        var xform = Transform(victim);
        _transform.AttachToGridOrMap(uid, dotoXform);
        _transform.AttachToGridOrMap(victim, xform);
        _transform.SetParent(victim, xform, uid, dotoXform);
        _transform.SetLocalPosition(victim, Vector2.Zero, xform);

        var fx = SetFx(victim, DotoTossMode.Held, comp.HoldMax, holder: uid);
        fx.Struggle = 0;

        comp.Carrying = victim;
        comp.CarryStart = now;
        comp.LastLift = now;
        Dirty(uid, comp);
        Movement.RefreshMovementSpeedModifiers(uid);

        _audio.PlayPvs(LiftSound, uid, AudioParams.Default.WithVolume(-4f));
        Say(uid, $"doto-lift-line-{_random.Next(1, 4)}");
        _popup.PopupEntity(Loc.GetString("doto-lift-popup", ("doto", uid), ("target", victim)), uid, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("doto-lift-target", ("doto", uid)), victim, victim, PopupType.LargeCaution);
    }

    private EntityUid? Release(EntityUid uid, DotoVisualsComponent comp)
    {
        var victim = comp.Carrying;
        comp.Carrying = null;
        comp.SwingEnd = TimeSpan.Zero;
        comp.SwingHits.Clear();
        Dirty(uid, comp);
        Movement.RefreshMovementSpeedModifiers(uid);

        if (victim is not { } v || TerminatingOrDeleted(v))
            return null;

        ClearFx(v);
        var xform = Transform(v);
        if (xform.ParentUid == uid)
            _transform.AttachToGridOrMap(v, xform);

        return v;
    }

    private void Drop(EntityUid uid, DotoVisualsComponent comp, string? popup = null)
    {
        if (Release(uid, comp) is not { } victim)
            return;

        Knock(victim, TimeSpan.FromSeconds(1.5));
        SetFx(victim, DotoTossMode.Flattened, TimeSpan.FromSeconds(0.6));
        _audio.PlayPvs(ThudSound, victim, AudioParams.Default.WithVolume(-4f));
        if (popup != null)
            _popup.PopupEntity(Loc.GetString(popup, ("doto", uid), ("target", victim)), uid, PopupType.Medium);
    }

    private void Hurl(EntityUid uid, DotoVisualsComponent comp, Vector2 dir, float distance, float speed)
    {
        if (Release(uid, comp) is not { } victim)
            return;

        if (dir.LengthSquared() < 0.01f)
            dir = Facing(uid);
        var n = Vector2.Normalize(dir);

        Knock(victim, comp.HurlKnockdown);
        var hurled = EnsureComp<DotoHurledComponent>(victim);
        hurled.Thrower = uid;
        hurled.Hit.Clear();

        _throwing.TryThrow(victim, n * distance, speed, uid, pushbackRatio: 0f, recoil: false, playSound: false, doSpin: true);

        comp.LastThrow = Timing.CurTime;
        Dirty(uid, comp);
        _audio.PlayPvs(WhooshSound, uid);
        _popup.PopupEntity(Loc.GetString("doto-throw-popup", ("doto", uid), ("target", victim)), uid, PopupType.Medium);
    }

    private void OnHurledHit(EntityUid uid, DotoHurledComponent comp, ThrowDoHitEvent args)
    {
        var target = args.Target;
        if (target == uid || target == comp.Thrower || comp.Hit.Contains(target) || !HasComp<MobStateComponent>(target))
            return;

        comp.Hit.Add(target);
        Knock(target, comp.Knockdown);
        _audio.PlayPvs(BonkSound, target);
        _popup.PopupEntity(Loc.GetString("doto-bowling-hit", ("target", target)), target, PopupType.Small);
    }

    private void OnHurledLand(Entity<DotoHurledComponent> ent, ref StopThrowEvent args)
    {
        var (uid, comp) = ent;
        var thrower = comp.Thrower;

        var radius = 0.9f;
        if (TryComp<DotoVisualsComponent>(thrower, out var tComp))
        {
            radius = tComp.BowlingRadius;
            comp.Knockdown = tComp.BowlingKnockdown;
        }

        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(uid).Coordinates, radius))
        {
            var t = mob.Owner;
            if (t == uid || t == thrower || comp.Hit.Contains(t))
                continue;
            comp.Hit.Add(t);
            Knock(t, comp.Knockdown);
        }

        if (!_mobState.IsDead(uid))
            SetFx(uid, DotoTossMode.Flattened, TimeSpan.FromSeconds(0.7));
        _audio.PlayPvs(ThudSound, uid);

        var count = comp.Hit.Count;
        var strike = tComp?.StrikeCount ?? 2;
        if (count >= strike)
        {
            _popup.PopupEntity(Loc.GetString("doto-strike", ("count", count)), uid, PopupType.LargeCaution);
            if (tComp != null && Exists(thrower))
            {
                tComp.LastHappy = Timing.CurTime;
                Dirty(thrower, tComp);
                Say(thrower, "doto-strike-line");
            }
        }
        else if (count == 1)
        {
            _popup.PopupEntity(Loc.GetString("doto-bowling-one"), uid, PopupType.Small);
        }

        RemCompDeferred<DotoHurledComponent>(uid);
    }

    private void OnStruggle(Entity<DotoTossedComponent> ent, ref MoveInputEvent args)
    {
        var comp = ent.Comp;
        if (comp.Mode != DotoTossMode.Held || !args.HasDirectionalMovement)
            return;
        if (comp.Holder is not { } holder || !TryComp<DotoVisualsComponent>(holder, out var hComp) || hComp.Carrying != ent.Owner)
            return;

        comp.Struggle++;
        if (comp.Struggle % 4 == 0)
            _popup.PopupEntity(Loc.GetString("doto-struggle", ("target", ent.Owner)), holder, PopupType.Small);

        if (comp.Struggle < hComp.StruggleToEscape)
            return;

        var victim = ent.Owner;
        Release(holder, hComp);
        Knock(victim, TimeSpan.FromSeconds(0.8));
        if (_stun.TryKnockdown(holder, TimeSpan.FromSeconds(1.5), true, drop: false))
        {
            hComp.LastTrip = Timing.CurTime;
            Dirty(holder, hComp);
        }
        _audio.PlayPvs(TripSound, holder, AudioParams.Default.WithVolume(-3f));
        _popup.PopupEntity(Loc.GetString("doto-struggle-escape", ("doto", holder), ("target", victim)), holder, PopupType.Medium);
    }

    private void TripWhileCarrying(EntityUid uid, DotoVisualsComponent comp, Vector2 velocity)
    {
        if (comp.Carrying == null)
            return;

        _popup.PopupEntity(Loc.GetString("doto-carry-trip", ("doto", uid)), uid, PopupType.Medium);
        Hurl(uid, comp, velocity, 3f, comp.HurlSpeed * 0.8f);
    }

    #endregion

    #region Карусель

    private void OnSwing(Entity<DotoVisualsComponent> ent, ref DotoSwingActionEvent args)
    {
        var (uid, comp) = ent;
        if (args.Handled || !_mobState.IsAlive(uid) || HasComp<KnockedDownComponent>(uid))
            return;

        if (comp.Carrying is not { } victim || comp.SwingEnd != TimeSpan.Zero)
        {
            _popup.PopupEntity(Loc.GetString("doto-swing-fail"), uid, uid);
            return;
        }

        args.Handled = true;
        var now = Timing.CurTime;
        comp.LastSwing = now;
        comp.SwingEnd = now + comp.SwingDuration;
        comp.SwingHits.Clear();

        comp.CarryStart = now;
        Dirty(uid, comp);

        SetFx(victim, DotoTossMode.Orbit, comp.SwingDuration, holder: uid);
        _audio.PlayPvs(WhooshSound, uid);
        Say(uid, $"doto-swing-line-{_random.Next(1, 3)}");
        _popup.PopupEntity(Loc.GetString("doto-swing-popup", ("doto", uid), ("target", victim)), uid, PopupType.Medium);
    }

    private static float SwingAngle(float k)
    {
        return MathF.PI * 2f * DotoTossedComponent.OrbitTurns * k - MathF.PI / 2f;
    }

    private void UpdateSwing(EntityUid uid, DotoVisualsComponent comp, TimeSpan now)
    {
        if (comp.SwingEnd == TimeSpan.Zero)
            return;

        if (comp.Carrying is not { } victim)
        {
            comp.SwingEnd = TimeSpan.Zero;
            return;
        }

        var center = _transform.GetMapCoordinates(uid);
        var k = (float) Math.Clamp(1 - (comp.SwingEnd - now).TotalSeconds / comp.SwingDuration.TotalSeconds, 0, 1);

        if (now < comp.SwingEnd)
        {
            var a = SwingAngle(k);
            var radial = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var point = new MapCoordinates(center.Position + radial * DotoTossedComponent.OrbitRadius, center.MapId);
            foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(point, 0.55f))
            {
                var t = mob.Owner;
                if (t == uid || t == victim || !comp.SwingHits.Add(t))
                    continue;

                Knock(t, comp.SwingKnockdown);
                _throwing.TryThrow(t, radial * 1.5f, 6f, uid, pushbackRatio: 0f, recoil: false, playSound: false);
                _audio.PlayPvs(BonkSound, t);
                _popup.PopupEntity(Loc.GetString("doto-swing-hit", ("target", t)), t, PopupType.Small);
            }
            return;
        }

        comp.SwingEnd = TimeSpan.Zero;
        var end = SwingAngle(1f);
        var dir = new Vector2(-MathF.Sin(end), MathF.Cos(end));
        Hurl(uid, comp, dir, comp.SwingThrowDistance, comp.SwingThrowSpeed);
        Say(uid, "doto-swing-release");

        comp.LastDizzy = now;
        Dirty(uid, comp);
        if (_random.Prob(comp.SwingDizzyFallChance) && _stun.TryKnockdown(uid, comp.TripKnockdown, true, drop: false))
        {
            comp.LastTrip = now;
            Dirty(uid, comp);
            _audio.PlayPvs(TripSound, uid, AudioParams.Default.WithVolume(-3f));
            _popup.PopupEntity(Loc.GetString("doto-dizzy-fall", ("doto", uid)), uid, PopupType.Medium);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("doto-dizzy", ("doto", uid)), uid, PopupType.Small);
        }
    }

    #endregion

    #region Дото-плюх

    private void OnFlop(Entity<DotoVisualsComponent> ent, ref DotoFlopActionEvent args)
    {
        var (uid, comp) = ent;
        if (args.Handled || !CanAct(uid, comp) || comp.SwingEnd != TimeSpan.Zero)
            return;

        var dir = _transform.ToMapCoordinates(args.Target).Position - _transform.GetWorldPosition(uid);
        var dist = Math.Min(dir.Length(), comp.FlopDistance);
        if (dist < 0.3f)
            return;

        args.Handled = true;
        var n = Vector2.Normalize(dir);
        comp.Flopping = true;
        comp.LastFlop = Timing.CurTime;
        Dirty(uid, comp);

        var flight = TimeSpan.FromSeconds(Math.Clamp(dist / comp.FlopSpeed, 0.25f, 1f));
        SetFx(uid, DotoTossMode.Airborne, flight, height: 0.9f, bounces: 1);

        Say(uid, $"doto-flop-line-{_random.Next(1, 3)}");
        _audio.PlayPvs(WhooshSound, uid);
        _throwing.TryThrow(uid, n * dist, comp.FlopSpeed, uid, pushbackRatio: 0f, recoil: false, playSound: false, doSpin: false);
    }

    private void FlopLand(EntityUid uid, DotoVisualsComponent comp)
    {
        comp.Flopping = false;
        comp.LastFlop = Timing.CurTime;
        Dirty(uid, comp);
        ClearFx(uid);

        var hit = 0;
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(uid).Coordinates, comp.FlopRadius))
        {
            var t = mob.Owner;
            if (t == uid || t == comp.Carrying)
                continue;

            Knock(t, comp.FlopKnockdown);
            SetFx(t, DotoTossMode.Flattened, comp.FlopKnockdown);
            RememberVictim(comp, t);
            hit++;
        }

        _audio.PlayPvs(ThudSound, uid);
        if (hit == 0)
        {
            if (_stun.TryKnockdown(uid, TimeSpan.FromSeconds(1.2), true, drop: false))
            {
                comp.LastTrip = Timing.CurTime;
                Dirty(uid, comp);
            }
            SetFx(uid, DotoTossMode.Flattened, TimeSpan.FromSeconds(1.2));
            _popup.PopupEntity(Loc.GetString("doto-flop-miss", ("doto", uid)), uid, PopupType.Medium);
            return;
        }

        _popup.PopupEntity(Loc.GetString(hit >= 3 ? "doto-flop-mega" : "doto-flop-hit", ("doto", uid), ("count", hit)),
            uid, hit >= 3 ? PopupType.LargeCaution : PopupType.Medium);
    }

    #endregion

    #region Доагэ

    private void OnToss(Entity<DotoVisualsComponent> ent, ref DotoTossActionEvent args)
    {
        var (uid, comp) = ent;
        var target = args.Target;
        if (args.Handled || !CanAct(uid, comp) || comp.Carrying != null || comp.TossTarget != null)
            return;
        if (target == uid || !_mobState.IsAlive(target) || HasComp<DotoTossedComponent>(target))
            return;

        args.Handled = true;
        var now = Timing.CurTime;

        var helpers = 0;
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(target).Coordinates, comp.TossHelperRange))
        {
            var h = mob.Owner;
            if (h == uid || h == target || !_mobState.IsAlive(h) || HasComp<DotoTossedComponent>(h))
                continue;
            helpers++;
            _popup.PopupEntity(Loc.GetString("doto-toss-helper", ("target", target)), h, h, PopupType.Small);
            if (helpers >= 3)
                break;
        }

        SetFx(target, DotoTossMode.Airborne, comp.TossDuration, height: 0.8f + 0.3f * helpers, bounces: 3);

        comp.LastToss = now;
        comp.TossTarget = target;
        comp.TossEnd = now + comp.TossDuration;
        comp.TossBounce = 0;
        comp.TossHelpers = helpers;
        Dirty(uid, comp);

        Say(uid, $"doto-toss-line-{_random.Next(1, 3)}");
        _popup.PopupEntity(Loc.GetString(helpers > 0 ? "doto-toss-popup-team" : "doto-toss-popup",
            ("doto", uid), ("target", target), ("count", helpers)), uid, PopupType.Medium);
    }

    private void UpdateToss(EntityUid uid, DotoVisualsComponent comp, TimeSpan now)
    {
        if (comp.TossTarget is not { } target)
            return;

        if (TerminatingOrDeleted(target))
        {
            comp.TossTarget = null;
            return;
        }

        var tooFar = (_transform.GetWorldPosition(target) - _transform.GetWorldPosition(uid)).Length() > 2.5f;
        var dotoDown = !_mobState.IsAlive(uid) || HasComp<KnockedDownComponent>(uid);

        if (now < comp.TossEnd && !tooFar && !dotoDown)
        {
            var bounce = (int) ((1 - (comp.TossEnd - now).TotalSeconds / comp.TossDuration.TotalSeconds) * 3);
            if (bounce > comp.TossBounce)
            {
                comp.TossBounce = bounce;
                _audio.PlayPvs(LiftSound, target, AudioParams.Default.WithVolume(-6f));
                _popup.PopupEntity(Loc.GetString("doto-toss-bounce"), target, PopupType.Small);
            }
            return;
        }

        comp.TossTarget = null;
        var helpers = comp.TossHelpers;
        var fumble = tooFar || dotoDown || _random.Prob(Math.Max(0.03f, comp.TossFumbleChance - 0.05f * helpers));

        if (fumble)
        {
            SetFx(target, DotoTossMode.Flattened, TimeSpan.FromSeconds(1));
            Knock(target, TimeSpan.FromSeconds(2));
            _audio.PlayPvs(ThudSound, target);
            RememberVictim(comp, target);
            comp.LastCry = now;
            Dirty(uid, comp);
            Say(uid, "doto-toss-fumble-line");
            _popup.PopupEntity(Loc.GetString("doto-toss-fumble", ("doto", uid), ("target", target)), target, PopupType.Medium);
            return;
        }

        ClearFx(target);
        Heal(target, comp.TossHeal + 2f * helpers, uid);
        AddBoost(target, comp.ChampionMultiplier, comp.ChampionTime);
        Spawn(HeartsEffect, Transform(target).Coordinates);
        _audio.PlayPvs(CheerSound, target);
        comp.LastHappy = now;
        Dirty(uid, comp);
        _popup.PopupEntity(Loc.GetString("doto-toss-success", ("target", target)), target, PopupType.Large);
    }

    #endregion

    #region Чехарда

    private void OnLeap(Entity<DotoVisualsComponent> ent, ref DotoLeapActionEvent args)
    {
        var (uid, comp) = ent;
        var target = args.Target;
        if (args.Handled || !CanAct(uid, comp) || target == uid)
            return;

        if (comp.Carrying != null)
        {
            _popup.PopupEntity(Loc.GetString("doto-leap-carrying"), uid, uid);
            return;
        }

        var from = _transform.GetMapCoordinates(uid);
        var tPos = _transform.GetWorldPosition(target);
        var d = tPos - from.Position;
        var n = d.LengthSquared() < 0.01f ? Facing(uid) : Vector2.Normalize(d);
        var land = new MapCoordinates(tPos + n * comp.LeapOver, from.MapId);

        if (!_interaction.InRangeUnobstructed(uid, land, d.Length() + comp.LeapOver + 0.5f,
                CollisionGroup.Impassable, e => e == target || HasComp<MobStateComponent>(e)))
        {
            _popup.PopupEntity(Loc.GetString("doto-leap-blocked"), uid, uid);
            return;
        }

        args.Handled = true;
        var now = Timing.CurTime;
        comp.LeapFrom = from.Position;
        comp.LeapTo = land.Position;
        comp.LeapEnd = now + comp.LeapDuration;
        comp.LeapTarget = target;
        comp.LeapClip = _random.Prob(comp.LeapClipChance);
        comp.LastLeap = now;
        Dirty(uid, comp);

        SetFx(uid, DotoTossMode.Airborne, comp.LeapDuration, height: 0.85f, bounces: 1);

        if (!HasComp<DotoTossedComponent>(target))
            SetFx(target, DotoTossMode.Flattened, TimeSpan.FromSeconds(0.6));
        _audio.PlayPvs(WhooshSound, uid, AudioParams.Default.WithVolume(-4f));
    }

    private void UpdateLeap(EntityUid uid, DotoVisualsComponent comp, TimeSpan now)
    {
        if (comp.LeapEnd == TimeSpan.Zero)
            return;

        var start = comp.LeapEnd - comp.LeapDuration;
        var k = (float) Math.Clamp((now - start).TotalSeconds / comp.LeapDuration.TotalSeconds, 0, 1);
        _transform.SetWorldPosition(uid, Vector2.Lerp(comp.LeapFrom, comp.LeapTo, k));
        if (k < 1f)
            return;

        comp.LeapEnd = TimeSpan.Zero;
        ClearFx(uid);
        var target = comp.LeapTarget;
        comp.LeapTarget = null;

        if (comp.LeapClip && target is { } clipped && Exists(clipped))
        {
            Knock(clipped, TimeSpan.FromSeconds(1.5));
            if (_stun.TryKnockdown(uid, comp.TripKnockdown, true, drop: false))
                comp.LastTrip = now;
            comp.LeapChain = 0;
            Dirty(uid, comp);
            RememberVictim(comp, clipped);
            _audio.PlayPvs(TripSound, uid, AudioParams.Default.WithVolume(-3f));
            _popup.PopupEntity(Loc.GetString("doto-leap-clip", ("doto", uid), ("target", clipped)), uid, PopupType.Medium);
            return;
        }

        if (now - comp.LastLeapLand <= comp.LeapChainWindow && target != comp.LastLeapTarget)
            comp.LeapChain++;
        else
            comp.LeapChain = 1;
        comp.LastLeapLand = now;
        comp.LastLeapTarget = target;

        var mult = Math.Min(1.2f + 0.1f * (comp.LeapChain - 1), 1.6f);
        AddBoost(uid, mult, TimeSpan.FromSeconds(3));
        if (comp.LeapChain > 1)
            _popup.PopupEntity(Loc.GetString("doto-leap-chain", ("count", comp.LeapChain)), uid, PopupType.Medium);
        else
            _popup.PopupEntity(Loc.GetString("doto-leap-popup", ("doto", uid)), uid, PopupType.Small);
        if (comp.LeapChain == 3)
            Say(uid, "doto-leap-chain-line");
    }

    #endregion

    private void UpdateInteractions(TimeSpan now)
    {
        var fxQuery = EntityQueryEnumerator<DotoTossedComponent>();
        while (fxQuery.MoveNext(out var fUid, out var fx))
        {
            if (fx.Mode is DotoTossMode.Held or DotoTossMode.Orbit)
            {
                if (fx.Holder is not { } h || !TryComp<DotoVisualsComponent>(h, out var hc) || hc.Carrying != fUid)
                {
                    var xf = Transform(fUid);
                    if (fx.Holder is { } old && xf.ParentUid == old)
                        _transform.AttachToGridOrMap(fUid, xf);
                    RemCompDeferred<DotoTossedComponent>(fUid);
                }
                continue;
            }

            var grace = fx.Mode == DotoTossMode.Airborne ? TimeSpan.FromSeconds(1.5) : TimeSpan.Zero;
            if (now >= fx.Start + fx.Duration + grace)
                RemCompDeferred<DotoTossedComponent>(fUid);
        }

        var query = EntityQueryEnumerator<DotoVisualsComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            UpdateLeap(uid, comp, now);
            UpdateToss(uid, comp, now);

            if (comp.Carrying is not { } victim)
                continue;

            if (TerminatingOrDeleted(victim) || Transform(victim).ParentUid != uid)
            {
                Release(uid, comp);
                continue;
            }

            if (!_mobState.IsAlive(uid) || HasComp<KnockedDownComponent>(uid))
            {
                Drop(uid, comp, "doto-lift-drop");
                continue;
            }

            UpdateSwing(uid, comp, now);
            if (comp.Carrying == null || comp.SwingEnd != TimeSpan.Zero)
                continue;

            if (now < comp.CarryStart + comp.HoldMax)
                continue;

            if (_random.Prob(comp.TiredFumbleChance))
            {
                Drop(uid, comp, "doto-lift-tired-fumble");
                if (_stun.TryKnockdown(uid, comp.TripKnockdown, true, drop: false))
                {
                    comp.LastTrip = now;
                    Dirty(uid, comp);
                }
                SetFx(uid, DotoTossMode.Flattened, TimeSpan.FromSeconds(1.5));
            }
            else
            {
                _popup.PopupEntity(Loc.GetString("doto-lift-tired", ("doto", uid)), uid, PopupType.Small);
                Hurl(uid, comp, Facing(uid), comp.HurlDistance * 0.5f, comp.HurlSpeed * 0.7f);
            }
        }
    }
}
