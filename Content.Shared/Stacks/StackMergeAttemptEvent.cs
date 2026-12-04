namespace Content.Shared.Stacks;

/// <summary>Raised on both stacks before transferring any items between them.</summary>
[ByRefEvent]
public struct StackMergeAttemptEvent(EntityUid donor, EntityUid recipient)
{
    public readonly EntityUid Donor = donor;
    public readonly EntityUid Recipient = recipient;
    public bool Cancelled;
}
