using System.Linq;
using Content.Shared._BlackM.Cargo.Workshop;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._BlackM.Cargo.Workshop;

public sealed partial class CargoWorkshopSystem
{
    private readonly record struct WorkshopInput(EntityUid Uid, ProtoId<CargoWorkshopCommodityPrototype> Commodity,
        int Count, int Consignment);

    private bool TryReadInput(EntityUid uid, out WorkshopInput input, EntityUid? station = null)
    {
        input = default;
        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
            !TryComp<StackComponent>(uid, out var stack) || stack.Unlimited || stack.Count <= 0)
            return false;
        if (TryComp<CargoIndustrialLotComponent>(uid, out var lot))
        {
            if (!_proto.HasIndex(lot.Commodity) || station.HasValue && lot.Station != station)
                return false;
            input = new WorkshopInput(uid, lot.Commodity, stack.Count, lot.Consignment);
            return true;
        }
        var commodity = _proto.EnumeratePrototypes<CargoWorkshopCommodityPrototype>()
            .FirstOrDefault(c => c.Native && c.InputStack is { } type && type.Id == stack.StackTypeId);
        if (commodity == null)
            return false;
        input = new WorkshopInput(uid, commodity.ID, stack.Count, 0);
        return true;
    }
}
