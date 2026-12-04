using Content.Client._BlackM.Audio;
using Content.Client.Audio;
using Content.Shared._BlackM.Elevator;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Client._BlackM.Elevator;

public sealed class ArrivalDriveSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ContentAudioSystem _contentAudio = default!;
    [Dependency] private BlackMAudioEffectStateSystem _effects = default!;
    [Dependency] private IRobustRandom _random = default!;

    private const string RadioCollection = "BlackMArrivalDriveRadio";
    private const string StaticCollection = "BlackMArrivalDriveRadioStatic";
    private const string RadioPreset = "BlackMCarRadio";

    private const float RadioVolume = -6f;
    private const float StaticVolume = -19f;
    private const float HissVolume = -27f;
    private const float HissNoisyVolume = -13f;
    private const float RadioDelay = 2.2f;
    private const float RadioFadeIn = 3f;
    private const float RadioFadeOut = 2.6f;
    private const float MaxStartOffset = 20f;
    private const float DuckGain = 0.4f;
    private const float DropoutMinGap = 9f;
    private const float DropoutMaxGap = 22f;

    private bool _active;
    private bool _radioStarted;
    private bool _fadingOut;
    private float _elapsed;
    private float _duration;
    private EntityUid? _radio;
    private EntityUid? _static;
    private EntityUid? _hiss;

    private bool _checkpoint;

    private float _fade;
    private float _duck = 1f;
    private float _duckUntil;
    private float _interferenceUntil;
    private float _signal = 1f;
    private float _nextSignalJitter;
    private float _nextDropout;
    private float _dropoutUntil;
    private float _dropoutGain = 1f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<BlackMArrivalDriveEvent>(OnDrive);
        SubscribeNetworkEvent<BlackMArrivalDrivePhaseEvent>(OnPhase);
        SubscribeNetworkEvent<BlackMArrivalDriveRadioFxEvent>(OnRadioFx);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        StopDrive();
    }

    private void OnDrive(BlackMArrivalDriveEvent ev)
    {
        StopDrive();

        if (!ev.Active)
            return;

        _active = true;
        _radioStarted = false;
        _fadingOut = false;
        _elapsed = 0f;
        _duration = ev.Duration;
        _checkpoint = ev.Checkpoint;

        _fade = 0f;
        _duck = 1f;
        _duckUntil = 0f;
        _interferenceUntil = 0f;
        _signal = 1f;
        _dropoutUntil = 0f;
        _dropoutGain = 1f;
        _nextDropout = RadioDelay + _random.NextFloat(DropoutMinGap, DropoutMaxGap);
    }

    private void OnPhase(BlackMArrivalDrivePhaseEvent ev)
    {
        if (!_active)
            return;

        FadeOutRadio();
    }

    private void OnRadioFx(BlackMArrivalDriveRadioFxEvent ev)
    {
        if (!_active)
            return;

        switch (ev.Fx)
        {
            case BlackMArrivalDriveRadioFx.Duck:
                _duckUntil = MathF.Max(_duckUntil, _elapsed + ev.Seconds);
                break;
            case BlackMArrivalDriveRadioFx.Interference:
                _interferenceUntil = MathF.Max(_interferenceUntil, _elapsed + ev.Seconds);
                break;
        }
    }

    private void FadeOutRadio()
    {
        if (_fadingOut)
            return;

        _fadingOut = true;
        _contentAudio.FadeOut(_radio, duration: RadioFadeOut);
        _contentAudio.FadeOut(_hiss, duration: RadioFadeOut);
        _radio = null;
        _hiss = null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!_active)
            return;

        _elapsed += frameTime;

        if (!_radioStarted && _elapsed >= RadioDelay)
        {
            _radioStarted = true;
            StartRadio();
        }

        if (!_checkpoint && !_fadingOut && _duration > 0f && _elapsed >= _duration - RadioFadeOut - 0.4f)
            FadeOutRadio();

        if (!_fadingOut && _radio != null)
            UpdateRadioVolume(frameTime);
    }

    private void UpdateRadioVolume(float frameTime)
    {
        _fade = MathF.Min(1f, _fade + frameTime / RadioFadeIn);

        var duckTarget = _elapsed < _duckUntil ? DuckGain : 1f;
        var duckSpeed = duckTarget < _duck ? 3f : 0.8f;
        _duck = MoveTowards(_duck, duckTarget, frameTime * duckSpeed);

        if (_elapsed >= _nextDropout)
        {
            _dropoutUntil = _elapsed + _random.NextFloat(0.12f, 0.4f);
            _dropoutGain = _random.NextFloat(0.15f, 0.45f);
            _nextDropout = _elapsed + _random.NextFloat(DropoutMinGap, DropoutMaxGap);
        }

        var interference = _elapsed < _interferenceUntil;
        float target;
        if (interference)
        {
            if (_elapsed >= _nextSignalJitter)
            {
                _signal = _random.NextFloat(0.03f, 0.55f);
                _nextSignalJitter = _elapsed + _random.NextFloat(0.05f, 0.18f);
            }

            target = _signal;
        }
        else
        {
            target = _elapsed < _dropoutUntil ? _dropoutGain : 1f;
        }

        var gain = MathF.Max(0.001f, _fade * _duck * target);
        _audio.SetVolume(_radio, RadioVolume + SharedAudioSystem.GainToVolume(gain));

        if (_hiss != null)
        {
            var noisy = interference || _elapsed < _dropoutUntil;
            var hissGain = MathF.Max(0.001f, _fade);
            var hissVolume = noisy ? HissNoisyVolume : HissVolume;
            _audio.SetVolume(_hiss, hissVolume + SharedAudioSystem.GainToVolume(hissGain));
        }
    }

    private static float MoveTowards(float value, float target, float step)
    {
        return value < target ? MathF.Min(target, value + step) : MathF.Max(target, value - step);
    }

    private void StartRadio()
    {
        var noise = _audio.PlayGlobal(new SoundCollectionSpecifier(StaticCollection), Filter.Local(), false,
            AudioParams.Default.WithVolume(StaticVolume));
        _static = noise?.Entity;

        var hiss = _audio.PlayGlobal(new SoundCollectionSpecifier(StaticCollection), Filter.Local(), false,
            AudioParams.Default
                .WithVolume(HissVolume - 30f)
                .WithLoop(true)
                .WithPitchScale(0.85f));
        _hiss = hiss?.Entity;

        var music = _audio.PlayGlobal(new SoundCollectionSpecifier(RadioCollection), Filter.Local(), false,
            AudioParams.Default
                .WithVolume(RadioVolume - 30f)
                .WithLoop(true)
                .WithPlayOffset(_random.NextFloat(0f, MaxStartOffset)));

        if (music == null)
            return;

        _radio = music.Value.Entity;
        _fade = 0f;

        _effects.SetOverrideEffect(new Entity<AudioComponent>(music.Value.Entity, music.Value.Component), RadioPreset);
        if (hiss != null)
            _effects.SetOverrideEffect(new Entity<AudioComponent>(hiss.Value.Entity, hiss.Value.Component), RadioPreset);
    }

    private void StopDrive()
    {
        _active = false;
        _audio.Stop(_radio);
        _audio.Stop(_static);
        _audio.Stop(_hiss);
        _radio = null;
        _static = null;
        _hiss = null;
    }
}
