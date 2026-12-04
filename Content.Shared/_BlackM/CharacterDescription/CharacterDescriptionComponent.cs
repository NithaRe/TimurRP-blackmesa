namespace Content.Shared._BlackM.CharacterDescription;

[RegisterComponent]
public sealed partial class CharacterDescriptionComponent : Component
{
    [DataField] public bool Automatic = true;
    [DataField] public string Face = "";
    [DataField] public string General = "";
}
