using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.Elevator;

[RegisterComponent, NetworkedComponent]
public sealed partial class BlackMArrivalDriveRiderComponent : Component;

public sealed class BlackMArrivalDriveRiderSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, InteractionAttemptEvent>(OnInteractAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, UseAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, ThrowAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, DropAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, PickupAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, ChangeDirectionAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, IsEquippingAttemptEvent>(OnEquipAttempt);
        SubscribeLocalEvent<BlackMArrivalDriveRiderComponent, IsUnequippingAttemptEvent>(OnUnequipAttempt);
    }

    private void OnInteractAttempt(Entity<BlackMArrivalDriveRiderComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnAttempt(EntityUid uid, BlackMArrivalDriveRiderComponent comp, CancellableEntityEventArgs args)
    {
        args.Cancel();
    }

    private void OnEquipAttempt(EntityUid uid, BlackMArrivalDriveRiderComponent comp, IsEquippingAttemptEvent args)
    {
        if (args.Equipee == uid)
            args.Cancel();
    }

    private void OnUnequipAttempt(EntityUid uid, BlackMArrivalDriveRiderComponent comp, IsUnequippingAttemptEvent args)
    {
        if (args.Unequipee == uid)
            args.Cancel();
    }
}
