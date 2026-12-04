using Content.Shared._BlackM.MeishoDoto;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Client.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.Client._BlackM.MeishoDoto;

public sealed class DotoVisualsSystem : SharedDotoSystem
{
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private static readonly TimeSpan MaxChargeFlight = TimeSpan.FromSeconds(2);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DotoVisualsComponent, DamageChangedEvent>(OnDamaged);
    }

    private void OnDamaged(Entity<DotoVisualsComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased)
            return;

        ent.Comp.HitUntil = Timing.CurTime + ent.Comp.HitDuration;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = Timing.CurTime;
        var query = EntityQueryEnumerator<DotoVisualsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var comp, out var sprite))
        {
            UpdateMovement(uid, comp, frameTime, now);
            var wanted = PickState(uid, comp, now);
            if (wanted == comp.CurrentState)
                continue;

            if (!_sprite.LayerMapTryGet((uid, sprite), comp.Layer, out var layer, false))
                continue;

            _sprite.LayerSetRsiState((uid, sprite), layer, wanted);
            _sprite.LayerSetAnimationTime((uid, sprite), layer, 0f);
            comp.CurrentState = wanted;
        }
    }

    private void UpdateMovement(EntityUid uid, DotoVisualsComponent comp, float frameTime, TimeSpan now)
    {
        var speed = 0f;
        if (TryComp<PhysicsComponent>(uid, out var physics))
            speed = physics.LinearVelocity.Length();

        var pos = _transform.GetWorldPosition(uid);
        if (comp.LastPosition is { } last && frameTime > 0f)
        {
            var delta = (pos - last).Length();
            if (delta < 1f)
                speed = MathF.Max(speed, delta / frameTime);
        }
        comp.LastPosition = pos;

        if (speed > comp.RunThreshold)
            comp.MovingUntil = now + comp.RunLinger;
    }

    private static bool Playing(TimeSpan now, TimeSpan start, TimeSpan duration)
    {
        return start != TimeSpan.Zero && now >= start && now < start + duration;
    }

    private string PickState(EntityUid uid, DotoVisualsComponent comp, TimeSpan now)
    {
        if (TryComp<MobStateComponent>(uid, out var mob) && mob.CurrentState is MobState.Dead or MobState.Critical)
            return comp.DeadState;

        if (!HasComp<KnockedDownComponent>(uid) && !HasComp<DotoTossedComponent>(uid) && DotoUlt.Active(comp, now))
            return comp.IdleState;

        if (Playing(now, comp.LastCharge, comp.ChargeDuration)
            || HasComp<ThrownItemComponent>(uid) && Playing(now, comp.LastCharge, MaxChargeFlight))
            return comp.ChargeState;

        if (Playing(now, comp.LastFlop, comp.FlopAnimDuration))
            return comp.FlopState;

        if (Playing(now, comp.LastLeap, comp.LeapDuration))
            return comp.LeapState;

        if (HasComp<KnockedDownComponent>(uid))
            return comp.TripState;

        if (now < comp.HitUntil)
            return comp.HitState;

        if (Playing(now, comp.LastSwing, comp.SwingDuration))
            return comp.SwingState;

        if (Playing(now, comp.LastThrow, comp.ThrowDuration))
            return comp.ThrowState;

        if (comp.Carrying != null)
        {
            if (Playing(now, comp.LastLift, comp.LiftDuration))
                return comp.LiftState;
            return now < comp.MovingUntil ? comp.CarryRunState : comp.CarryState;
        }

        if (Playing(now, comp.LastToss, comp.TossDuration))
            return comp.TossState;

        if (Playing(now, comp.LastDizzy, comp.DizzyDuration))
            return comp.DizzyState;

        if (Playing(now, comp.LastFluster, comp.FlusterDuration))
            return comp.FlusterState;

        if (now < comp.LastAttack + comp.AttackDuration)
            return comp.AttackState;

        if (Playing(now, comp.LastHug, comp.HugDuration))
            return comp.HugState;

        if (Playing(now, comp.LastEat, comp.EatDuration))
            return comp.EatState;

        if (Playing(now, comp.LastCry, comp.CryDuration))
            return comp.CryState;

        if (Playing(now, comp.LastBow, comp.BowDuration))
            return comp.BowState;

        if (Playing(now, comp.LastCheer, comp.CheerDuration))
            return comp.CheerState;

        var moving = now < comp.MovingUntil;
        if (!moving && now < comp.LastHappy + comp.HappyDuration)
            return comp.HappyState;

        return moving ? comp.RunState : comp.IdleState;
    }
}
