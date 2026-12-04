namespace Content.Server._BlackM.MeishoDoto;

[RegisterComponent]
public sealed partial class DotoHurledComponent : Component
{
    [ViewVariables] public EntityUid Thrower;
    [ViewVariables] public HashSet<EntityUid> Hit = new();
    [ViewVariables] public TimeSpan Knockdown = TimeSpan.FromSeconds(2);
}
