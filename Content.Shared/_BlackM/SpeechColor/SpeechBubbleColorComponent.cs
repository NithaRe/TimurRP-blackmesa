using Robust.Shared.GameStates;

namespace Content.Shared._BlackM.SpeechColor;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SpeechBubbleColorComponent : Component
{
    [DataField, AutoNetworkedField, ViewVariables(VVAccess.ReadWrite)]
    public Color? TextColor;
}
