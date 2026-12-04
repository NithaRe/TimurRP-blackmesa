using Content.Shared.Stacks;

namespace Content.Shared._BlackM.Cargo.Workshop;

public sealed class CargoIndustrialLotSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CargoIndustrialLotComponent, StackMergeAttemptEvent>(OnMergeAttempt);
        SubscribeLocalEvent<CargoIndustrialLotComponent, StackSplitEvent>(OnSplit);
    }

    private void OnMergeAttempt(Entity<CargoIndustrialLotComponent> ent, ref StackMergeAttemptEvent args)
    {
        var otherUid = args.Donor == ent.Owner ? args.Recipient : args.Donor;
        if (!TryComp<CargoIndustrialLotComponent>(otherUid, out var other) ||
            ent.Comp.Commodity != other.Commodity || ent.Comp.Consignment != other.Consignment ||
            ent.Comp.Manufactured != other.Manufactured ||
            ent.Comp.Station.HasValue && other.Station.HasValue && ent.Comp.Station != other.Station)
        {
            args.Cancelled = true;
            return;
        }
        // Unclaimed expedition salvage can join an owned stack without changing ownership of either.
        if (ent.Comp.Station == null && other.Station != null)
        {
            ent.Comp.Station = other.Station;
            Dirty(ent);
        }
        else if (other.Station == null && ent.Comp.Station != null)
        {
            other.Station = ent.Comp.Station;
            Dirty(otherUid, other);
        }
    }

    private void OnSplit(Entity<CargoIndustrialLotComponent> ent, ref StackSplitEvent args)
    {
        if (!TryComp<CargoIndustrialLotComponent>(args.NewId, out var split))
            return;
        split.Commodity = ent.Comp.Commodity;
        split.Consignment = ent.Comp.Consignment;
        split.Station = ent.Comp.Station;
        split.Manufactured = ent.Comp.Manufactured;
        Dirty(args.NewId, split);
    }
}
