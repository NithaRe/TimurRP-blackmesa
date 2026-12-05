using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client.Gameplay;
using Content.Client.Weapons.Ranged.Systems;
using Content.Goobstation.Common.Weapons.Ranged;
using Content.Shared._BlackM.CCVar;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable.Components;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Weapons.Crosshair;

public sealed partial class GunCrosshairSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;

    private const float CooldownThreshold = 0.35f;
    private const float FadeSpeed = 9f;
    private const float ColorSharpness = 14f;

    private const float SpreadExpandSharpness = 30f;
    private const float SpreadRecoverSharpness = 10f;

    public static readonly Color NormalColor = new(0.96f, 0.97f, 0.98f, 0.92f);
    public static readonly Color TargetColor = new(1f, 0.38f, 0.34f, 0.95f);
    public static readonly Color BlockedColor = new(1f, 0.76f, 0.32f, 0.9f);
    public static readonly Color EmptyColor = new(0.58f, 0.6f, 0.64f, 0.8f);

    private bool _crosshairEnabled;

    private EntityUid? _lastGun;
    private TimeSpan _lastNextFire;
    private int _lastAmmo;
    private float _cooldownTotal;
    private float _spreadTarget;
    private bool _snapSpread = true;

    public bool Active { get; private set; }
    public float Alpha { get; private set; }
    public bool DrawsCrosshair => Active && _crosshairEnabled;
    public bool CrosshairVisible => _crosshairEnabled && Alpha > 0.01f;

    public MapId Map { get; private set; }
    public float CooldownProgress { get; private set; } = 1f;
    public bool ShowCooldown { get; private set; }
    public int Ammo { get; private set; }
    public int Capacity { get; private set; }
    public bool OnTarget { get; private set; }
    public bool Blocked { get; private set; }
    public bool Empty => Capacity > 0 && Ammo <= 0;
    public Color CurrentColor { get; private set; } = NormalColor;

    public float SpreadAngle { get; private set; }

    public Vector2 OriginScreen { get; private set; }

    public float PixelsPerTile { get; private set; } = 32f;

    private Color TargetStateColor =>
        Empty ? EmptyColor :
        Blocked ? BlockedColor :
        OnTarget ? TargetColor :
        NormalColor;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, BlackMCVars.GunCrosshairEnabled, OnCrosshairChanged, true);
    }

    public override void Shutdown()
    {
        _overlay.RemoveOverlay<GunCrosshairOverlay>();

        base.Shutdown();
    }

    private void OnCrosshairChanged(bool value)
    {
        _crosshairEnabled = value;

        if (value && !_overlay.HasOverlay<GunCrosshairOverlay>())
            _overlay.AddOverlay(new GunCrosshairOverlay(_input, _cache, this));
        else if (!value)
            _overlay.RemoveOverlay<GunCrosshairOverlay>();
    }

    public bool TryGetAiming(EntityUid user, out EntityUid shooter, out EntityUid gunUid, [NotNullWhen(true)] out GunComponent? gun)
    {
        shooter = user;
        gunUid = default;
        gun = null;

        if (!TryComp<CombatModeComponent>(user, out var combat) || !combat.IsInCombatMode)
            return false;

        if (_mobState.IsIncapacitated(user))
            return false;

        if (TryComp<MechPilotComponent>(user, out var pilot))
            shooter = pilot.Mech;

        return _gun.TryGetGun(shooter, out gunUid, out gun);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        Active = _crosshairEnabled && TryUpdate();

        if (!Active)
        {
            _lastGun = null;
            _snapSpread = true;
        }
        else if (_snapSpread)
        {
            SpreadAngle = _spreadTarget;
            _snapSpread = false;
        }
        else
        {
            var sharpness = _spreadTarget > SpreadAngle ? SpreadExpandSharpness : SpreadRecoverSharpness;
            SpreadAngle += (_spreadTarget - SpreadAngle) * (1f - MathF.Exp(-sharpness * frameTime));
        }

        var fade = frameTime * FadeSpeed;
        Alpha = Active ? MathF.Min(1f, Alpha + fade) : MathF.Max(0f, Alpha - fade);
        CurrentColor = Color.InterpolateBetween(CurrentColor, TargetStateColor, 1f - MathF.Exp(-ColorSharpness * frameTime));
    }

    private bool TryUpdate()
    {
        if (_player.LocalEntity is not { } user ||
            !TryGetAiming(user, out var shooter, out var gunUid, out var gun))
            return false;

        var mouseScreen = _input.MouseScreenPosition;
        if (!mouseScreen.IsValid || !ReferenceEquals(_ui.CurrentlyHovered, _eye.MainViewport))
            return false;

        var mouse = _eye.PixelToMap(mouseScreen);
        var origin = _xform.GetMapCoordinates(shooter);
        if (mouse.MapId == MapId.Nullspace || mouse.MapId != origin.MapId)
            return false;

        Map = origin.MapId;

        var curTime = _timing.CurTime;

        var ammoEv = new GetAmmoCountEvent();
        RaiseLocalEvent(gunUid, ref ammoEv);
        Ammo = ammoEv.Count;
        Capacity = ammoEv.Capacity;

        _spreadTarget = GetSpreadTheta(gun, curTime);

        var originScreen = _eye.MapToScreen(origin).Position;
        var tileScreen = _eye.MapToScreen(new MapCoordinates(origin.Position + Vector2.UnitX, origin.MapId)).Position;
        OriginScreen = originScreen;
        var ppt = Vector2.Distance(originScreen, tileScreen);
        if (float.IsFinite(ppt) && ppt > 0.01f)
            PixelsPerTile = ppt;

        if (_lastGun != gunUid)
        {
            _lastGun = gunUid;
            _snapSpread = true;
            _lastNextFire = gun.NextFire;
            _cooldownTotal = 0f;
        }
        else if (gun.NextFire > _lastNextFire)
        {
            if (Capacity == 0 || Ammo < _lastAmmo)
                _cooldownTotal = (float) (gun.NextFire - curTime).TotalSeconds;

            _lastNextFire = gun.NextFire;
        }

        _lastAmmo = Ammo;

        var remaining = (float) (gun.NextFire - curTime).TotalSeconds;
        ShowCooldown = remaining > 0f && _cooldownTotal >= CooldownThreshold;
        CooldownProgress = ShowCooldown ? Math.Clamp(1f - remaining / _cooldownTotal, 0f, 1f) : 1f;

        Blocked = !_actionBlocker.CanAttack(shooter) ||
                  TryComp<ChamberMagazineAmmoProviderComponent>(gunUid, out var chamber) && chamber.BoltClosed == false ||
                  HasComp<GunRequiresWieldComponent>(gunUid) &&
                  TryComp<WieldableComponent>(gunUid, out var wieldable) && !wieldable.Wielded;

        OnTarget = IsAimingAtMob(user, shooter, mouse);
        return true;
    }

    private static float GetSpreadTheta(GunComponent gun, TimeSpan curTime)
    {
        var min = Math.Min(gun.MinAngleModified.Theta, gun.MaxAngleModified.Theta);
        var max = Math.Max(gun.MinAngleModified.Theta, gun.MaxAngleModified.Theta);
        var elapsed = Math.Max(0d, (curTime - gun.LastFire).TotalSeconds);
        var theta = (float) Math.Clamp(gun.CurrentAngle.Theta - gun.AngleDecayModified.Theta * elapsed, min, max);
        return float.IsFinite(theta) ? Math.Clamp(theta, 0f, 1.2f) : 0f;
    }

    private bool IsAimingAtMob(EntityUid user, EntityUid shooter, MapCoordinates mouse)
    {
        if (_state.CurrentState is not GameplayStateBase screen)
            return false;

        foreach (var ent in screen.GetClickableEntities(mouse))
        {
            if (ent == user || ent == shooter)
                continue;

            if (TryComp<MobStateComponent>(ent, out var mob) && !_mobState.IsDead(ent, mob))
                return true;
        }

        return false;
    }
}
