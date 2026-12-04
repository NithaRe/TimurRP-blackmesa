using Robust.Shared.Prototypes;
using Content.Shared._BlackM.Cargo.Workshop;

namespace Content.Server._BlackM.Cargo.Workshop;

[RegisterComponent]
public sealed partial class CargoWorkshopStationComponent : Component
{
    public TimeSpan RefreshAt;
    public TimeSpan ConsignmentAvailableAt;
    public int NextContract = 1;
    public Dictionary<string, int> Prices = new();
    public Dictionary<string, int> Stocks = new();
    public List<string> Offers = new();
    public List<WorkshopContract> Contracts = new();
    public Dictionary<int, WorkshopPendingDelivery> Pending = new();
    public List<string> Journal = new();
    public Dictionary<string, int> Completed = new();
}

public sealed class WorkshopContract
{
    public int Number;
    public string Template = "";
    public string Product = "";
    public int Quantity;
    public int Delivered;
    public int UnitPrice;
    public bool Consigned;
    public bool Active = true;
}

public sealed class WorkshopPendingDelivery
{
    public string Name = "";
    public TimeSpan MarketExpiresAt;
    public int Consignment;
    public Dictionary<ProtoId<CargoWorkshopCommodityPrototype>, int> Contents = new();
}
