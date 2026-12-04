using System.Linq;
using Content.Shared._BlackM.MeishoDoto;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Audio;

namespace Content.Server._BlackM.MeishoDoto;

public sealed partial class DotoSystem
{
    private static readonly SoundSpecifier UltBurstSound = new SoundPathSpecifier("/Audio/Effects/holy.ogg");
    private const float UltThanks = 17.4f;

    private void InitializeUltimate()
    {
        SubscribeLocalEvent<DotoVisualsComponent, DotoUltimateActionEvent>(OnUltimate);
    }

    private void OnUltimate(Entity<DotoVisualsComponent> ent, ref DotoUltimateActionEvent args)
    {
        if (args.Handled)
            return;

        var (uid, comp) = ent;
        var now = Timing.CurTime;
        if (DotoUlt.Active(comp, now) || !CanAct(uid, comp) || comp.Carrying != null)
        {
            _popup.PopupEntity(Loc.GetString("doto-ult-fail-popup"), uid, uid, PopupType.SmallCaution);
            return;
        }

        args.Handled = true;
        comp.LastUltimate = now;
        comp.UltimateEnd = TimeSpan.Zero;
        comp.UltStage = 0;
        Dirty(uid, comp);
        Movement.RefreshMovementSpeedModifiers(uid);

        _popup.PopupEntity(Loc.GetString("doto-ult-start-popup", ("doto", uid)), uid, PopupType.Large);
        Say(uid, "doto-ult-say-start");
    }

    private void UpdateUltimate(TimeSpan now)
    {
        var query = EntityQueryEnumerator<DotoVisualsComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.LastUltimate == TimeSpan.Zero || comp.UltimateEnd != TimeSpan.Zero)
                continue;

            if (!_mobState.IsAlive(uid)
                || comp.UltStage < 2 && (HasComp<KnockedDownComponent>(uid) || HasComp<DotoTossedComponent>(uid)))
            {
                EndUltimate(uid, comp, now, true);
                continue;
            }

            var t = DotoUlt.Elapsed(comp, now);
            switch (comp.UltStage)
            {
                case 0 when t >= DotoUlt.FinaleLand:
                    comp.UltStage = 1;
                    UltFinale(uid, comp);
                    break;

                case 1 when t >= UltThanks:
                    comp.UltStage = 2;
                    Say(uid, "doto-ult-say-thanks");
                    break;

                case 2 when t >= DotoUlt.Total:
                    EndUltimate(uid, comp, now, false);
                    break;
            }
        }
    }

    private void EndUltimate(EntityUid uid, DotoVisualsComponent comp, TimeSpan now, bool cancelled)
    {
        comp.UltimateEnd = now;
        comp.UltStage = 0;
        Dirty(uid, comp);
        Movement.RefreshMovementSpeedModifiers(uid);

        if (cancelled)
            _popup.PopupEntity(Loc.GetString("doto-ult-cancel-popup", ("doto", uid)), uid, PopupType.MediumCaution);
    }

    private void UltFinale(EntityUid uid, DotoVisualsComponent comp)
    {
        var coords = _transform.GetMapCoordinates(uid);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(coords, comp.UltFinaleRadius).ToList())
        {
            if (!_mobState.IsAlive(mob.Owner))
                continue;

            Heal(mob.Owner, comp.UltFinaleHeal, uid);
            if (mob.Owner != uid)
                AddBoost(mob.Owner, comp.UltFinaleBoost, comp.UltFinaleBoostTime);
        }

        _audio.PlayPvs(UltBurstSound, uid, AudioParams.Default.WithVolume(-4f));
        _audio.PlayPvs(CheerSound, uid, AudioParams.Default.WithVolume(1f));
        Say(uid, "doto-ult-say-finish");
    }
}
