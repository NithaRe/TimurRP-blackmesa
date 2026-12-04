using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Cargo.Workshop;

[Serializable, NetSerializable]
public enum WorkshopMachineKind : byte { Disassembler = 1, Press, Extruder, Assembler, Separator, Packer, Sorter, Buffer }

[Serializable, NetSerializable]
public enum WorkshopVisuals : byte { State }

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CargoIndustrialLotComponent : Component
{
    [DataField(required: true), AutoNetworkedField] public ProtoId<CargoWorkshopCommodityPrototype> Commodity;
    [DataField, AutoNetworkedField] public int Consignment;
    [ViewVariables, AutoNetworkedField] public EntityUid? Station;
    [ViewVariables, AutoNetworkedField] public bool Manufactured;
}

[RegisterComponent]
public sealed partial class CargoWorkshopMachineComponent : Component
{
    [DataField] public WorkshopMachineKind Kind = WorkshopMachineKind.Disassembler;
    [DataField] public string? Recipe;
    [DataField] public bool Enabled;
    [DataField] public bool Automatic = true;
    [DataField] public int InputCapacity = 16;
    [DataField] public int OutputCapacity = 6;
    [DataField] public string? Filter;
    [DataField] public float InputOffset = 0.7f;
    [DataField] public float OutputOffset = 0.8f;
    [DataField] public float IdlePower = 5f;
    [DataField] public float WorkingPower = 100f;
    [DataField] public TimeSpan PackingDuration = TimeSpan.FromSeconds(8);
    [ViewVariables] public string Status = "workshop-status-idle";
    [ViewVariables] public float Progress;
}

[RegisterComponent]
public sealed partial class CargoWorkshopTerminalComponent : Component;

[RegisterComponent]
public sealed partial class CargoIndustrialShipmentComponent : Component
{
    [ViewVariables] public EntityUid Station;
    [ViewVariables] public int Contract;
    [ViewVariables] public string Product = string.Empty;
    [ViewVariables] public int Quantity;
    [ViewVariables] public bool Committed;
    [ViewVariables] public Dictionary<EntityUid, int> Contents = new();
}
