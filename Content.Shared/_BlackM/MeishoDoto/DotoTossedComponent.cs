using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.MeishoDoto;

[Serializable, NetSerializable]
public enum DotoTossMode : byte
{
    Held,

    Orbit,

    Airborne,

    Flattened,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DotoTossedComponent : Component
{
    public const float OrbitRadius = 1.1f;

    public const float OrbitTurns = 3f;

    public const float HeldHeight = 1.05f;

    [ViewVariables, AutoNetworkedField] public DotoTossMode Mode;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan Start = TimeSpan.Zero;

    [ViewVariables, AutoNetworkedField] public TimeSpan Duration = TimeSpan.FromSeconds(1);

    [ViewVariables, AutoNetworkedField] public float Height = 1f;

    [ViewVariables, AutoNetworkedField] public int Bounces = 1;

    [ViewVariables, AutoNetworkedField] public EntityUid? Holder;

    [ViewVariables] public int Struggle;

    [ViewVariables] public System.Numerics.Vector2? OrigOffset;
    [ViewVariables] public System.Numerics.Vector2? OrigScale;
    [ViewVariables] public int? OrigDrawDepth;
}
