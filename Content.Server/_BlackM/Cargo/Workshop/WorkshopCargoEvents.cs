using Robust.Shared.GameObjects;

namespace Content.Server._BlackM.Cargo.Workshop;

/// <summary>
/// Directed at an export root. Handled quotes replace native pricing, including zero-value rejections.
/// </summary>
[ByRefEvent]
public struct WorkshopExportQuoteEvent
{
    public bool Handled;
    public double Price;
}

/// <summary>
/// Directed at an export root after native validation. Accepting handlers must return a positive
/// amount no greater than MaximumPrice and only update bookkeeping; the lift credits the bank.
/// </summary>
[ByRefEvent]
public struct WorkshopExportCommitEvent(EntityUid station, double maximumPrice)
{
    public EntityUid Station = station;
    public double MaximumPrice = maximumPrice;
    public bool Handled;
    public bool Accepted;
    public int Amount;
}

/// <summary>
/// Broadcast after a lift delivery spawns and before it enters cargo transit.
/// </summary>
[ByRefEvent]
public readonly record struct WorkshopImportSpawnedEvent(EntityUid Station, EntityUid Item, int OrderId);

/// <summary>
/// Broadcast after the lift refunds the remaining delivery units for an order.
/// </summary>
[ByRefEvent]
public readonly record struct WorkshopImportRefundedEvent(EntityUid Station, int OrderId);
