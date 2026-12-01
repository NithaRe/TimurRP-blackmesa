using Robust.Shared.Audio;
using Robust.Shared.GameObjects;

namespace Content.Server._BlackM.Combine;

[RegisterComponent]
public sealed partial class DamageHitSoundComponent : Component
{
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    [DataField]
    public float MinDamage = 3f;

    [DataField]
    public float Cooldown = 0.9f;

    [ViewVariables]
    public TimeSpan NextSound = TimeSpan.Zero;
}
