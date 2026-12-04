using Robust.Shared.Prototypes;
using Content.Shared.Stacks;

namespace Content.Shared._BlackM.Cargo.Workshop;

[Prototype]
public sealed partial class CargoWorkshopCommodityPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public EntProtoId Entity;
    [DataField] public int PurchasePrice;
    [DataField] public int Stock = 12;
    [DataField] public bool Product;
    [DataField] public bool Native;
    [DataField] public ProtoId<StackPrototype>? InputStack;
}

[Prototype]
public sealed partial class CargoWorkshopRecipePrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public LocId Name;
    [DataField] public WorkshopMachineKind Machine;
    [DataField] public Dictionary<ProtoId<CargoWorkshopCommodityPrototype>, int> Inputs = new();
    [DataField] public Dictionary<ProtoId<CargoWorkshopCommodityPrototype>, int> Outputs = new();
    [DataField] public TimeSpan Duration = TimeSpan.FromSeconds(15);
    [DataField] public bool OwnedOnly;
}

[Prototype]
public sealed partial class CargoWorkshopContractPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public ProtoId<CargoWorkshopCommodityPrototype> Product;
    [DataField] public int Quantity = 4;
    [DataField] public int UnitPrice = 200;
    [DataField] public bool Consigned;
    [DataField] public Dictionary<ProtoId<CargoWorkshopCommodityPrototype>, int> Supplied = new();
}
