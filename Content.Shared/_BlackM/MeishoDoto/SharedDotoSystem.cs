using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Standing;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Timing;

namespace Content.Shared._BlackM.MeishoDoto;

public abstract class SharedDotoSystem : EntitySystem
{
    [Dependency] protected readonly IGameTiming Timing = default!;
    [Dependency] protected readonly MovementSpeedModifierSystem Movement = default!;
    [Dependency] protected readonly ActionBlockerSystem Blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DotoVisualsComponent, MeleeAttackEvent>(OnMeleeAttack);
        SubscribeLocalEvent<DotoVisualsComponent, InteractionSuccessEvent>(OnPetted);

        SubscribeLocalEvent<DotoSpeedBoostComponent, ComponentStartup>(OnBoostStartup);
        SubscribeLocalEvent<DotoSpeedBoostComponent, ComponentShutdown>(OnBoostShutdown);
        SubscribeLocalEvent<DotoSpeedBoostComponent, RefreshMovementSpeedModifiersEvent>(OnBoostRefresh);

        SubscribeLocalEvent<DotoVisualsComponent, RefreshMovementSpeedModifiersEvent>(OnCarryRefresh);
        SubscribeLocalEvent<DotoTossedComponent, ComponentStartup>(OnTossedStartup);
        SubscribeLocalEvent<DotoTossedComponent, ComponentShutdown>(OnTossedShutdown);
        SubscribeLocalEvent<DotoTossedComponent, UpdateCanMoveEvent>(OnTossedCanMove);
        SubscribeLocalEvent<DotoTossedComponent, StandAttemptEvent>(OnTossedStand);
        SubscribeLocalEvent<DotoTossedComponent, PullAttemptEvent>(OnTossedPull);
    }

    private void OnMeleeAttack(Entity<DotoVisualsComponent> ent, ref MeleeAttackEvent args)
    {
        ent.Comp.LastAttack = Timing.CurTime;
        Dirty(ent);
    }

    private void OnPetted(Entity<DotoVisualsComponent> ent, ref InteractionSuccessEvent args)
    {
        ent.Comp.LastHappy = Timing.CurTime;
        Dirty(ent);
        OnPettedBy(ent, args.User);
    }

    protected virtual void OnPettedBy(Entity<DotoVisualsComponent> ent, EntityUid user) { }

    private void OnBoostStartup(Entity<DotoSpeedBoostComponent> ent, ref ComponentStartup args)
    {
        Movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnBoostShutdown(Entity<DotoSpeedBoostComponent> ent, ref ComponentShutdown args)
    {
        Movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnBoostRefresh(Entity<DotoSpeedBoostComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        args.ModifySpeed(ent.Comp.Multiplier, ent.Comp.Multiplier);
    }

    private void OnCarryRefresh(Entity<DotoVisualsComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Carrying != null)
            args.ModifySpeed(ent.Comp.CarrySpeedMultiplier, ent.Comp.CarrySpeedMultiplier);

        var ult = DotoUlt.SpeedMultiplier(ent.Comp, Timing.CurTime);
        if (ult != 1f)
            args.ModifySpeed(ult, ult);
    }

    private void OnTossedStartup(Entity<DotoTossedComponent> ent, ref ComponentStartup args)
    {
        Blocker.UpdateCanMove(ent);
    }

    private void OnTossedShutdown(Entity<DotoTossedComponent> ent, ref ComponentShutdown args)
    {
        Blocker.UpdateCanMove(ent);
    }

    private void OnTossedCanMove(Entity<DotoTossedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;
        if (ent.Comp.Mode != DotoTossMode.Flattened)
            args.Cancel();
    }

    private void OnTossedStand(Entity<DotoTossedComponent> ent, ref StandAttemptEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;
        if (ent.Comp.Mode is DotoTossMode.Held or DotoTossMode.Orbit)
            args.Cancel();
    }

    private void OnTossedPull(Entity<DotoTossedComponent> ent, ref PullAttemptEvent args)
    {
        if (args.PulledUid == ent.Owner && ent.Comp.Mode is DotoTossMode.Held or DotoTossMode.Orbit)
            args.Cancelled = true;
    }
}
