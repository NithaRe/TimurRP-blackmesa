using Content.Shared.DoAfter;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._BlackM.Elevator;

public static class BlackMArrivalDrive
{
    public const float Speed = 6f;

    public const float LaneSpacing = 256f;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BlackMArrivalDriveCarComponent : Component
{
    [DataField, AutoNetworkedField]
    public float FakeSpeed = BlackMArrivalDrive.Speed;
}

[Serializable, NetSerializable]
public sealed class BlackMArrivalDriveEvent : EntityEventArgs
{
    public readonly bool Active;
    public readonly NetEntity Car;
    public readonly float Duration;

    public readonly bool Checkpoint;

    public BlackMArrivalDriveEvent(bool active, NetEntity car, float duration, bool checkpoint = false)
    {
        Active = active;
        Car = car;
        Duration = duration;
        Checkpoint = checkpoint;
    }
}

public enum BlackMArrivalDrivePhase : byte
{
    Checkpoint,

    Outro,
}

[Serializable, NetSerializable]
public sealed class BlackMArrivalDrivePhaseEvent : EntityEventArgs
{
    public readonly BlackMArrivalDrivePhase Phase;

    public BlackMArrivalDrivePhaseEvent(BlackMArrivalDrivePhase phase)
    {
        Phase = phase;
    }
}

public enum BlackMArrivalDriveRadioFx : byte
{
    Duck,

    Interference,
}

[Serializable, NetSerializable]
public sealed class BlackMArrivalDriveRadioFxEvent : EntityEventArgs
{
    public readonly BlackMArrivalDriveRadioFx Fx;
    public readonly float Seconds;

    public BlackMArrivalDriveRadioFxEvent(BlackMArrivalDriveRadioFx fx, float seconds)
    {
        Fx = fx;
        Seconds = seconds;
    }
}

[Serializable, NetSerializable]
public sealed partial class BlackMArrivalDriveGuardInspectDoAfterEvent : SimpleDoAfterEvent;
