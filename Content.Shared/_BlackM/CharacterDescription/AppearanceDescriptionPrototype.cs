using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared._BlackM.CharacterDescription;

public enum AppearanceHairLength : byte { Shaved, Short, Medium, Long, VeryLong, Tied }

[Prototype("appearanceDescription")]
public sealed partial class AppearanceDescriptionPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public Dictionary<AppearanceHairLength, HashSet<ProtoId<MarkingPrototype>>> HairLengths = new();
    [DataField] public HashSet<ProtoId<MarkingPrototype>> AdditionalMarkings = new();
}
