using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Maths;

namespace Content.Shared._BlackM.Combine;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CombineVisorComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Tint = Color.FromHex("#3FB6FF");
}
