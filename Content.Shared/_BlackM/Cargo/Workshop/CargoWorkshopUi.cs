using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Cargo.Workshop;

[Serializable, NetSerializable]
public enum WorkshopUiKey : byte { Terminal, Machine }

public static class CargoWorkshopLimits
{
    public const int MaximumBulkPurchase = 20;
    public const int MaximumNativePurchase = 20;
    public const int AutomaticShipmentBatch = 8;
}

[Serializable, NetSerializable]
public enum WorkshopCommand : byte { Purchase, AcceptContract, CancelContract, SelectRecipe, Toggle, CancelJob, EjectInput, EjectOutput, Pack, SetFilter }

[Serializable, NetSerializable]
public sealed class WorkshopRequestMessage(WorkshopCommand command, string id = "", int amount = 1) : BoundUserInterfaceMessage
{
    public WorkshopCommand Command = command;
    public string Id = id;
    public int Amount = amount;
}

[Serializable, NetSerializable]
public sealed class WorkshopItemEntry
{
    public string Id = "";
    public string ProtoId = "";
    public string Name = "";
    public int Amount;
    public int Required;
    public int Consignment;
}

[Serializable, NetSerializable]
public sealed class WorkshopRecipeEntry
{
    public string Id = "";
    public string Name = "";
    public string Machine = "";
    public float Seconds;
    public bool Available;
    public List<WorkshopItemEntry> Inputs = new();
    public List<WorkshopItemEntry> Outputs = new();
}

[Serializable, NetSerializable]
public sealed class WorkshopSupplyEntry
{
    public string Id = "";
    public string ProtoId = "";
    public string Name = "";
    public int Price;
    public int Stock;
    public int MaximumOrder = CargoWorkshopLimits.MaximumNativePurchase;
    public List<WorkshopItemEntry> Yield = new();
}

[Serializable, NetSerializable]
public sealed class WorkshopContractEntry
{
    public int Number;
    public string Id = "";
    public string Name = "";
    public string ProductProtoId = "";
    public string ProductName = "";
    public int Requested;
    public int Delivered;
    public int Reserved;
    public int UnitPrice;
    public bool Consigned;
    public bool Active;
    public bool CanAccept;
}

[Serializable, NetSerializable]
public sealed class WorkshopMachineEntry
{
    public NetEntity Entity;
    public string Name = "";
    public string Recipe = "";
    public string Status = "";
    public float Progress;
    public int InputCount;
    public int OutputCount;
}

[Serializable, NetSerializable]
public sealed class WorkshopTerminalState : BoundUserInterfaceState
{
    public int Balance;
    public int RefreshSeconds;
    public List<WorkshopSupplyEntry> Supplies = new();
    public List<WorkshopContractEntry> Contracts = new();
    public List<WorkshopMachineEntry> Machines = new();
    public List<string> Deliveries = new();
}

[Serializable, NetSerializable]
public sealed class WorkshopMachineState : BoundUserInterfaceState
{
    public string Name = "";
    public WorkshopMachineKind Kind;
    public bool Powered;
    public bool Enabled;
    public bool Working;
    public string Status = "";
    public string RecipeId = "";
    public string FilterId = "";
    public float Progress;
    public int InputCapacity;
    public int OutputCapacity;
    public List<WorkshopRecipeEntry> Recipes = new();
    public List<WorkshopItemEntry> Inputs = new();
    public List<WorkshopItemEntry> Outputs = new();
    public List<WorkshopContractEntry> Contracts = new();
    public List<WorkshopItemEntry> Commodities = new();
}
