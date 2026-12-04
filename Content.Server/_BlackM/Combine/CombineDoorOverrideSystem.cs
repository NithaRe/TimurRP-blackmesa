using Content.Shared._BlackM.Combine;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Popups;

namespace Content.Server._BlackM.Combine;

public sealed partial class CombineDoorOverrideSystem : EntitySystem
{
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedPopupSystem _popups = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CombineSoldierComponent, CombineDoorOverrideEvent>(OnDoorOverride);
    }

    private void OnDoorOverride(EntityUid soldier, CombineSoldierComponent component, CombineDoorOverrideEvent args)
    {
        if (args.Handled || !TryComp<DoorComponent>(args.Target, out var door)
            || door.State is not (DoorState.Closed or DoorState.Denying or DoorState.Welded))
            return;

        if (_doors.TryOpen(args.Target, door))
            args.Handled = true;
        else
            _popups.PopupEntity(Loc.GetString("combine-door-override-blocked"), args.Target, soldier);
    }
}
