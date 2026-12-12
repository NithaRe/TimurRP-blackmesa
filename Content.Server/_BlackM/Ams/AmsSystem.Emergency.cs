using Content.Server.GameTicking;
using Content.Shared._BlackM.Ams;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._BlackM.Ams;

/// <summary>Raised by natural intervention growth, not by a surge caused by the AMS itself.</summary>
public sealed class AmsInterventionReachedMaxEvent : EntityEventArgs;

public sealed partial class AmsSystem
{
    private enum AmsStartReason : byte { Standard, Intervention, Emergency }

    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    // Remember the original character and owner, not their current ID card or job assignment.
    private readonly Dictionary<EntityUid, NetUserId> _roundStartDirectors = new();
    private bool _launchCommitted;

    private void InitializeEmergencyLaunch()
    {
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnRoundStartDirector);
        SubscribeLocalEvent<AmsInterventionReachedMaxEvent>(OnMaximumIntervention);
        SubscribeLocalEvent<AmsComponent, AmsEmergencyButtonMessage>(OnEmergencyButton);
    }

    private void OnRoundStartDirector(PlayerSpawnCompleteEvent ev)
    {
        if (!ev.LateJoin && ev.JobId == "Captain" && _minds.TryGetMind(ev.Mob, out var mind, out _))
            _roundStartDirectors[mind] = ev.Player.UserId;
    }

    private void OnMaximumIntervention(AmsInterventionReachedMaxEvent ev)
    {
        if (_launchCommitted || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        var machines = EntityQueryEnumerator<AmsComponent>();
        while (machines.MoveNext(out var uid, out var ams))
        {
            if (ams.Status != AmsStatus.Inactive || Transform(uid).GridUid == null)
                continue;

            StartSync(uid, ams, null, AmsStartReason.Intervention);
            return;
        }
    }

    private void OnEmergencyButton(EntityUid uid, AmsComponent ams, AmsEmergencyButtonMessage ev)
    {
        TryEmergencyAction(uid, ams, ev.Actor, ev.Launch);
    }

    private bool TryEmergencyAction(EntityUid uid, AmsComponent ams, EntityUid actor, bool launch)
    {
        if (!CanEmergencyAction(uid, ams, actor, launch, out var denial))
        {
            if (denial != null)
                _popup.PopupEntity(Loc.GetString(denial), uid, actor);
            return false;
        }

        if (launch)
            StartSync(uid, ams, null, AmsStartReason.Emergency);
        else
        {
            ams.EmergencyPermitAt = _timing.CurTime + AmsHelpers.EmergencyPermitDelay;
            ams.EmergencyPermitAnnounced = false;
            Announce(Loc.GetString("ams-emergency-requested"), AnnounceSound, Color.Gray);
            PushUi(uid, ams);
        }
        return true;
    }

    private bool CanEmergencyAction(EntityUid uid, AmsComponent ams, EntityUid actor, bool launch, out string? denial)
    {
        denial = null;
        if (_launchCommitted || _ticker.RunLevel != GameRunLevel.InRound || ams.Status != AmsStatus.Inactive ||
            !_mobState.IsAlive(actor) || !_interaction.InRangeUnobstructed(actor, uid))
            return false;

        if (!AmsHelpers.EmergencyRequestOpen(_ticker.RoundDuration()))
            denial = "ams-emergency-too-early";
        else if (launch)
        {
            if (!AmsHelpers.EmergencyPermitReady(_timing.CurTime, ams.EmergencyPermitAt))
                denial = "ams-emergency-no-permit";
        }
        else if (ams.EmergencyPermitAt != null)
            denial = "ams-emergency-already-requested";
        else if (!TryComp<ActorComponent>(actor, out var session) ||
                 !_minds.TryGetMind(actor, out var mind, out var mindComp) || mindComp.OwnedEntity != actor ||
                 !_roundStartDirectors.TryGetValue(mind, out var director) || director != session.PlayerSession.UserId)
            denial = "ams-emergency-director-only";

        return denial == null;
    }

    private void UpdateEmergencyPermit(EntityUid uid, AmsComponent ams, TimeSpan now)
    {
        if (_launchCommitted || ams.EmergencyPermitAnnounced || ams.EmergencyPermitAt is not { } at || now < at)
            return;

        ams.EmergencyPermitAnnounced = true;
        Announce(Loc.GetString("ams-emergency-authorized"), AnnounceSound, Color.Gray);
        PushUi(uid, ams);
    }
}
