using System.Linq;
using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Shared._BlackM.MeishoDoto;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Goobstation.Maths.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._BlackM.MeishoDoto;

public sealed partial class DotoSystem : SharedDotoSystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly ChatSystem _chat = default!;

    private static readonly SoundSpecifier TripSound = new SoundPathSpecifier("/Audio/Effects/slip.ogg");
    private static readonly SoundSpecifier WhooshSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");
    private static readonly SoundSpecifier BonkSound = new SoundPathSpecifier("/Audio/Effects/hit_kick.ogg");
    private static readonly SoundSpecifier CheerSound = new SoundPathSpecifier("/Audio/Effects/chime.ogg");
    private static readonly SoundSpecifier BiteSound = new SoundPathSpecifier("/Audio/Effects/bite.ogg");
    private static readonly string[] CrySounds =
    {
        "/Audio/Voice/Human/cry_female_1.ogg",
        "/Audio/Voice/Human/cry_female_2.ogg",
        "/Audio/Voice/Human/cry_female_3.ogg",
        "/Audio/Voice/Human/cry_female_4.ogg",
    };

    private const string HeartsEffect = "EffectHearts";
    private const string CarrotProto = "FoodCarrot";
    private const string HealGroup = "Brute";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DotoVisualsComponent, DotoCheerActionEvent>(OnCheer);
        SubscribeLocalEvent<DotoVisualsComponent, DotoChargeActionEvent>(OnCharge);
        SubscribeLocalEvent<DotoVisualsComponent, DotoHugActionEvent>(OnHug);
        SubscribeLocalEvent<DotoVisualsComponent, DotoCarrotActionEvent>(OnCarrot);
        SubscribeLocalEvent<DotoVisualsComponent, DotoCryActionEvent>(OnCry);
        SubscribeLocalEvent<DotoVisualsComponent, DotoBowActionEvent>(OnBow);

        SubscribeLocalEvent<DotoVisualsComponent, ThrowDoHitEvent>(OnChargeHit);
        SubscribeLocalEvent<DotoVisualsComponent, StopThrowEvent>(OnChargeStop);

        InitializeInteractions();
        InitializeUltimate();
    }

    #region Действия

    private void OnCheer(Entity<DotoVisualsComponent> ent, ref DotoCheerActionEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(ent))
            return;
        args.Handled = true;

        var (uid, comp) = ent;
        var now = Timing.CurTime;
        comp.LastCheer = now;
        Dirty(uid, comp);

        Say(uid, $"doto-cheer-line-{_random.Next(1, 4)}");
        _audio.PlayPvs(CheerSound, uid, AudioParams.Default.WithVolume(-2f));
        AddBoost(uid, comp.CheerSelfMultiplier, comp.CheerBoostTime);

        var allies = 0;
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(uid).Coordinates, comp.CheerRange))
        {
            if (mob.Owner == uid || !_mobState.IsAlive(mob.Owner))
                continue;

            AddBoost(mob.Owner, comp.CheerAllyMultiplier, comp.CheerBoostTime);
            _popup.PopupEntity(Loc.GetString("doto-cheer-ally", ("doto", uid)), mob.Owner, mob.Owner, PopupType.Medium);
            allies++;
        }

        _popup.PopupEntity(Loc.GetString(allies > 0 ? "doto-cheer-popup-team" : "doto-cheer-popup", ("doto", uid)), uid, PopupType.Medium);
    }

    private void OnCharge(Entity<DotoVisualsComponent> ent, ref DotoChargeActionEvent args)
    {
        var (uid, comp) = ent;
        if (args.Handled || !_mobState.IsAlive(uid) || HasComp<KnockedDownComponent>(uid))
            return;

        var from = _transform.GetMapCoordinates(uid);
        var to = _transform.ToMapCoordinates(args.Target);
        if (from.MapId != to.MapId)
            return;

        var dir = to.Position - from.Position;
        if (dir.LengthSquared() < 0.04f)
            return;

        args.Handled = true;
        var dist = MathF.Min(dir.Length(), comp.ChargeDistance);

        comp.Charging = true;
        comp.ChargeHit = false;
        comp.LastCharge = Timing.CurTime;
        Dirty(uid, comp);

        Say(uid, $"doto-charge-line-{_random.Next(1, 4)}");
        _audio.PlayPvs(WhooshSound, uid);
        _throwing.TryThrow(uid, Vector2.Normalize(dir) * dist, comp.ChargeSpeed, uid,
            pushbackRatio: 0f, recoil: false, playSound: false, doSpin: false);
    }

    private void OnChargeHit(EntityUid uid, DotoVisualsComponent comp, ThrowDoHitEvent args)
    {
        if (!comp.Charging || comp.ChargeHit)
            return;

        var victim = args.Target;
        if (victim == uid || !HasComp<MobStateComponent>(victim))
            return;

        comp.ChargeHit = true;
        _stun.TryKnockdown(victim, comp.ChargeVictimKnockdown, true);
        _stun.TryKnockdown(uid, comp.ChargeSelfKnockdown, true, drop: false);
        _audio.PlayPvs(BonkSound, victim);
        _popup.PopupEntity(Loc.GetString("doto-charge-hit", ("doto", uid), ("target", victim)), victim, PopupType.MediumCaution);
        RememberVictim(comp, victim);
    }

    private void OnChargeStop(Entity<DotoVisualsComponent> ent, ref StopThrowEvent args)
    {
        var (uid, comp) = ent;

        if (comp.Flopping)
        {
            FlopLand(uid, comp);
            return;
        }

        if (!comp.Charging)
            return;

        comp.Charging = false;
        if (comp.ChargeHit || !_mobState.IsAlive(uid) || !_random.Prob(comp.ChargeFaceplantChance))
            return;

        if (!_stun.TryKnockdown(uid, comp.TripKnockdown, true, drop: false))
            return;

        comp.LastTrip = Timing.CurTime;
        Dirty(uid, comp);
        _audio.PlayPvs(TripSound, uid, AudioParams.Default.WithVolume(-3f));
        _popup.PopupEntity(Loc.GetString("doto-charge-faceplant", ("doto", uid)), uid, PopupType.Medium);
    }

    private void OnHug(Entity<DotoVisualsComponent> ent, ref DotoHugActionEvent args)
    {
        var (uid, comp) = ent;
        if (args.Handled || !_mobState.IsAlive(uid))
            return;

        var target = args.Target;
        if (target == uid || !HasComp<MobStateComponent>(target) || _mobState.IsDead(target))
        {
            _popup.PopupEntity(Loc.GetString("doto-hug-fail"), uid, uid);
            return;
        }

        args.Handled = true;
        comp.LastHug = Timing.CurTime;
        Dirty(uid, comp);

        Heal(target, comp.HugHeal, uid);
        Spawn(HeartsEffect, Transform(target).Coordinates);
        _audio.PlayPvs(WhooshSound, target, AudioParams.Default.WithVolume(-4f));
        _popup.PopupEntity(Loc.GetString("doto-hug-popup", ("doto", uid), ("target", target)), target, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("doto-hug-target", ("doto", uid)), target, target, PopupType.Medium);

        if (TryComp<DotoVisualsComponent>(target, out var other))
        {
            other.LastHappy = Timing.CurTime;
            Dirty(target, other);
        }
    }

    private void OnCarrot(Entity<DotoVisualsComponent> ent, ref DotoCarrotActionEvent args)
    {
        var (uid, comp) = ent;
        if (args.Handled || !_mobState.IsAlive(uid))
            return;
        args.Handled = true;

        comp.LastEat = Timing.CurTime;
        Dirty(uid, comp);

        Heal(uid, comp.CarrotHeal, uid);
        _audio.PlayPvs(BiteSound, uid);
        _popup.PopupEntity(Loc.GetString("doto-carrot-popup", ("doto", uid)), uid, PopupType.Medium);

        if (!_random.Prob(comp.SpareCarrotChance))
            return;

        Spawn(CarrotProto, Transform(uid).Coordinates);
        Say(uid, "doto-carrot-spare-line");
    }

    private void OnCry(Entity<DotoVisualsComponent> ent, ref DotoCryActionEvent args)
    {
        var (uid, comp) = ent;
        if (args.Handled || !_mobState.IsAlive(uid))
            return;
        args.Handled = true;

        var now = Timing.CurTime;
        comp.LastCry = now;
        comp.SadUntil = now + comp.ConsoleWindow;
        Dirty(uid, comp);

        _audio.PlayPvs(new SoundPathSpecifier(_random.Pick(CrySounds)), uid, AudioParams.Default.WithVolume(-4f));
        _popup.PopupEntity(Loc.GetString("doto-cry-popup", ("doto", uid)), uid, PopupType.Medium);

        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(uid).Coordinates, comp.CryRange))
        {
            if (mob.Owner == uid || !_mobState.IsAlive(mob.Owner))
                continue;
            _popup.PopupEntity(Loc.GetString("doto-cry-nearby", ("doto", uid)), uid, mob.Owner);
        }
    }

    private void OnBow(Entity<DotoVisualsComponent> ent, ref DotoBowActionEvent args)
    {
        var (uid, comp) = ent;
        if (args.Handled || !_mobState.IsAlive(uid))
            return;
        args.Handled = true;

        var now = Timing.CurTime;
        comp.LastBow = now;
        Dirty(uid, comp);

        Say(uid, $"doto-bow-line-{_random.Next(1, 5)}");

        if (comp.LastVictim is not { } victim
            || now > comp.LastVictimTime + comp.ApologyWindow
            || TerminatingOrDeleted(victim)
            || !_mobState.IsAlive(victim))
            return;

        var a = _transform.GetMapCoordinates(uid);
        var b = _transform.GetMapCoordinates(victim);
        if (a.MapId != b.MapId || (a.Position - b.Position).Length() > comp.ApologyRange)
            return;

        comp.LastVictim = null;
        Heal(victim, comp.ApologyHeal, uid);
        Spawn(HeartsEffect, Transform(victim).Coordinates);
        _popup.PopupEntity(Loc.GetString("doto-bow-apology", ("doto", uid), ("target", victim)), victim, PopupType.Medium);
    }

    #endregion

    #region Поглаживания

    protected override void OnPettedBy(Entity<DotoVisualsComponent> ent, EntityUid user)
    {
        var (uid, comp) = ent;
        var now = Timing.CurTime;

        if (now < comp.SadUntil)
        {
            comp.SadUntil = TimeSpan.Zero;
            comp.PetStreak = 0;
            Heal(user, comp.ConsoleHeal, uid);
            Spawn(HeartsEffect, Transform(user).Coordinates);
            AddBoost(uid, comp.DeterminationMultiplier, comp.DeterminationTime);
            _popup.PopupEntity(Loc.GetString("doto-consoled", ("doto", uid), ("user", user)), uid, PopupType.Medium);
            Say(uid, "doto-consoled-line");
            return;
        }

        if (now > comp.PetStreakStart + comp.PetComboWindow)
        {
            comp.PetStreak = 0;
            comp.PetStreakStart = now;
        }

        comp.PetStreak++;
        if (comp.PetStreak < comp.PetComboCount)
            return;

        comp.PetStreak = 0;
        comp.LastFluster = now;
        Dirty(uid, comp);
        AddBoost(uid, 1.25f, TimeSpan.FromSeconds(5));
        Spawn(HeartsEffect, Transform(uid).Coordinates);
        _popup.PopupEntity(Loc.GetString("doto-fluster-popup", ("doto", uid)), uid, PopupType.Medium);
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = Timing.CurTime;

        var boosts = EntityQueryEnumerator<DotoSpeedBoostComponent>();
        while (boosts.MoveNext(out var bUid, out var boost))
        {
            if (now >= boost.ExpireTime)
                RemCompDeferred<DotoSpeedBoostComponent>(bUid);
        }

        UpdateInteractions(now);
        UpdateUltimate(now);

        var query = EntityQueryEnumerator<DotoVisualsComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var comp, out var physics))
        {
            var down = HasComp<KnockedDownComponent>(uid);
            if (down)
                comp.WasDown = true;
            else if (comp.WasDown)
            {
                comp.WasDown = false;
                if (_mobState.IsAlive(uid))
                {
                    AddBoost(uid, comp.DeterminationMultiplier, comp.DeterminationTime);
                    comp.LastCheer = now;
                    Dirty(uid, comp);
                    _popup.PopupEntity(Loc.GetString("doto-determined-popup", ("doto", uid)), uid, PopupType.Small);
                }
            }

            var velocity = physics.LinearVelocity;
            if (down
                || comp.Charging
                || comp.Flopping
                || comp.LeapEnd != TimeSpan.Zero
                || comp.SwingEnd != TimeSpan.Zero
                || DotoUlt.Active(comp, now)

                || velocity.Length() < comp.TripSpeed * (comp.Carrying != null ? comp.CarrySpeedMultiplier : 1f)
                || now < comp.LastTrip + comp.TripCooldown
                || !_mobState.IsAlive(uid))
            {
                comp.TripAccumulator = 0f;
                continue;
            }

            comp.TripAccumulator += frameTime;
            if (comp.TripAccumulator < 1f)
                continue;
            comp.TripAccumulator -= 1f;

            var tripChance = comp.TripChancePerSecond * (comp.Carrying != null ? comp.CarryTripChanceMultiplier : 1f);
            if (!_random.Prob(Math.Min(tripChance, 1f)))
                continue;

            if (!_stun.TryKnockdown(uid, comp.TripKnockdown, true, drop: false))
                continue;

            comp.LastTrip = now;
            Dirty(uid, comp);
            _audio.PlayPvs(TripSound, uid, AudioParams.Default.WithVolume(-3f));
            _popup.PopupEntity(Loc.GetString("doto-trip-popup", ("doto", uid)), uid, PopupType.Medium);

            TripWhileCarrying(uid, comp, velocity);
            Domino(uid, comp, velocity);
        }
    }

    private void Domino(EntityUid uid, DotoVisualsComponent comp, Vector2 velocity)
    {
        if (velocity.LengthSquared() < 0.01f)
            return;

        var ahead = _transform.GetMapCoordinates(uid).Offset(Vector2.Normalize(velocity) * 0.8f);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(ahead, 0.6f))
        {
            if (mob.Owner == uid || !_mobState.IsAlive(mob.Owner))
                continue;

            if (!_stun.TryKnockdown(mob.Owner, comp.DominoKnockdown, true))
                continue;

            _popup.PopupEntity(Loc.GetString("doto-domino-popup", ("doto", uid), ("target", mob.Owner)), mob.Owner, PopupType.MediumCaution);
            RememberVictim(comp, mob.Owner);
            break;
        }
    }

    #region Хелперы

    private void RememberVictim(DotoVisualsComponent comp, EntityUid victim)
    {
        comp.LastVictim = victim;
        comp.LastVictimTime = Timing.CurTime;
    }

    private void Say(EntityUid uid, string locId)
    {
        _chat.TrySendInGameICMessage(uid, Loc.GetString(locId), InGameICChatType.Speak, ChatTransmitRange.Normal,
            ignoreActionBlocker: true);
    }

    private void Heal(EntityUid target, float amount, EntityUid origin)
    {
        if (amount <= 0f || !_proto.TryIndex<DamageGroupPrototype>(HealGroup, out var group))
            return;

        var heal = new DamageSpecifier(group, FixedPoint2.New(-amount));
        _damage.TryChangeDamage(target, heal, true, false, origin: origin);
    }

    private void AddBoost(EntityUid target, float multiplier, TimeSpan time)
    {
        var expire = Timing.CurTime + time;
        if (TryComp<DotoSpeedBoostComponent>(target, out var boost))
        {
            boost.Multiplier = MathF.Max(boost.Multiplier, multiplier);
            if (expire > boost.ExpireTime)
                boost.ExpireTime = expire;
        }
        else
        {
            boost = AddComp<DotoSpeedBoostComponent>(target);
            boost.Multiplier = multiplier;
            boost.ExpireTime = expire;
        }

        Dirty(target, boost);
        Movement.RefreshMovementSpeedModifiers(target);
    }

    #endregion
}
