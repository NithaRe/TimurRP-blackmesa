using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Timing;

namespace Content.Server._BlackM.Combine;

public sealed class DamageHitSoundSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DamageHitSoundComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnDamageChanged(EntityUid uid, DamageHitSoundComponent comp, DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta == null)
            return;

        if (args.DamageDelta.GetTotal() < comp.MinDamage)
            return;

        if (_mobState.IsDead(uid))
            return;

        var now = _timing.CurTime;
        if (now < comp.NextSound)
            return;

        comp.NextSound = now + TimeSpan.FromSeconds(comp.Cooldown);
        _audio.PlayPvs(comp.Sound, uid);
    }
}
