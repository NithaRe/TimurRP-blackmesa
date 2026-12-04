using Content.Shared._BlackM.Cargo.Workshop;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._BlackM.Cargo.Workshop;

[UsedImplicitly]
public sealed class CargoWorkshopTerminalBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CargoWorkshopTerminalWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<CargoWorkshopTerminalWindow>();
        _window.Request += message => SendMessage(message);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WorkshopTerminalState workshop)
            _window?.UpdateState(workshop);
    }
}

[UsedImplicitly]
public sealed class CargoWorkshopMachineBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CargoWorkshopMachineWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<CargoWorkshopMachineWindow>();
        _window.Request += message => SendMessage(message);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WorkshopMachineState workshop)
            _window?.UpdateState(workshop);
    }
}
