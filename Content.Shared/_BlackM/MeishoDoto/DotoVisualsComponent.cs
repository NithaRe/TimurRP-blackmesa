using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._BlackM.MeishoDoto;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class DotoVisualsComponent : Component
{
    [DataField]
    public string Layer = "doto_body";

    [DataField] public string IdleState = "doto";
    [DataField] public string RunState = "doto_run";
    [DataField] public string HitState = "doto_hit";
    [DataField] public string AttackState = "doto_attack";
    [DataField] public string HappyState = "doto_happy";
    [DataField] public string TripState = "doto_trip";
    [DataField] public string DeadState = "doto_dead";

    [DataField] public string CheerState = "doto_cheer";
    [DataField] public string ChargeState = "doto_charge";
    [DataField] public string HugState = "doto_hug";
    [DataField] public string EatState = "doto_eat";
    [DataField] public string CryState = "doto_cry";
    [DataField] public string BowState = "doto_bow";
    [DataField] public string FlusterState = "doto_fluster";

    [DataField] public TimeSpan HitDuration = TimeSpan.FromSeconds(0.36);
    [DataField] public TimeSpan AttackDuration = TimeSpan.FromSeconds(0.39);
    [DataField] public TimeSpan HappyDuration = TimeSpan.FromSeconds(0.96);
    [DataField] public TimeSpan CheerDuration = TimeSpan.FromSeconds(1.3);
    [DataField] public TimeSpan ChargeDuration = TimeSpan.FromSeconds(0.6);
    [DataField] public TimeSpan HugDuration = TimeSpan.FromSeconds(1.4);
    [DataField] public TimeSpan EatDuration = TimeSpan.FromSeconds(1.76);
    [DataField] public TimeSpan CryDuration = TimeSpan.FromSeconds(2.4);
    [DataField] public TimeSpan BowDuration = TimeSpan.FromSeconds(1.3);
    [DataField] public TimeSpan FlusterDuration = TimeSpan.FromSeconds(1.44);

    [DataField] public float RunThreshold = 0.25f;

    [DataField] public TimeSpan RunLinger = TimeSpan.FromSeconds(0.15);

    [DataField] public float TripSpeed = 4.2f;
    [DataField] public float TripChancePerSecond = 0.015f;
    [DataField] public TimeSpan TripKnockdown = TimeSpan.FromSeconds(1.6);
    [DataField] public TimeSpan TripCooldown = TimeSpan.FromSeconds(20);

    [DataField] public TimeSpan DominoKnockdown = TimeSpan.FromSeconds(1.2);

    [DataField] public float ChargeDistance = 4f;
    [DataField] public float ChargeSpeed = 9f;
    [DataField] public TimeSpan ChargeVictimKnockdown = TimeSpan.FromSeconds(2);
    [DataField] public TimeSpan ChargeSelfKnockdown = TimeSpan.FromSeconds(1);
    [DataField] public float ChargeFaceplantChance = 0.35f;

    [DataField] public float HugHeal = 4f;
    [DataField] public float CarrotHeal = 6f;
    [DataField] public float SpareCarrotChance = 0.3f;

    [DataField] public float CheerRange = 3f;
    [DataField] public float CheerSelfMultiplier = 1.3f;
    [DataField] public float CheerAllyMultiplier = 1.15f;
    [DataField] public TimeSpan CheerBoostTime = TimeSpan.FromSeconds(6);

    [DataField] public float CryRange = 4f;
    [DataField] public TimeSpan ConsoleWindow = TimeSpan.FromSeconds(12);
    [DataField] public float ConsoleHeal = 3f;

    [DataField] public int PetComboCount = 3;
    [DataField] public TimeSpan PetComboWindow = TimeSpan.FromSeconds(8);

    [DataField] public float DeterminationMultiplier = 1.2f;
    [DataField] public TimeSpan DeterminationTime = TimeSpan.FromSeconds(4);

    [DataField] public TimeSpan ApologyWindow = TimeSpan.FromSeconds(15);
    [DataField] public float ApologyRange = 2.5f;
    [DataField] public float ApologyHeal = 2f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastAttack = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastHappy = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastTrip = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastCheer = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastCharge = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastHug = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastEat = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastCry = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastBow = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastFluster = TimeSpan.Zero;

    [DataField] public string LiftState = "doto_lift";
    [DataField] public string CarryState = "doto_carry";
    [DataField] public string CarryRunState = "doto_carry_run";
    [DataField] public string ThrowState = "doto_throw";
    [DataField] public string SwingState = "doto_swing";
    [DataField] public string DizzyState = "doto_dizzy";
    [DataField] public string FlopState = "doto_flop";
    [DataField] public string TossState = "doto_toss";
    [DataField] public string LeapState = "doto_leap";

    [DataField] public TimeSpan LiftDuration = TimeSpan.FromSeconds(0.45);
    [DataField] public TimeSpan ThrowDuration = TimeSpan.FromSeconds(0.45);
    [DataField] public TimeSpan FlopAnimDuration = TimeSpan.FromSeconds(1.3);
    [DataField] public TimeSpan DizzyDuration = TimeSpan.FromSeconds(2.4);

    [DataField] public float MaxLiftMass = 120f;
    [DataField] public float LiftPickRadius = 0.8f;
    [DataField] public float LiftRange = 1.6f;
    [DataField] public TimeSpan HoldMax = TimeSpan.FromSeconds(7);
    [DataField] public float HurlDistance = 5f;
    [DataField] public float HurlSpeed = 9f;
    [DataField] public TimeSpan HurlKnockdown = TimeSpan.FromSeconds(2.5);
    [DataField] public int StruggleToEscape = 8;
    [DataField] public float TiredFumbleChance = 0.35f;

    [DataField] public float CarrySpeedMultiplier = 0.8f;

    [DataField] public float CarryTripChanceMultiplier = 3f;

    [DataField] public TimeSpan SwingDuration = TimeSpan.FromSeconds(1.6);
    [DataField] public TimeSpan SwingKnockdown = TimeSpan.FromSeconds(1.5);
    [DataField] public float SwingThrowDistance = 5f;
    [DataField] public float SwingThrowSpeed = 10f;
    [DataField] public float SwingDizzyFallChance = 0.4f;

    [DataField] public float FlopDistance = 4f;
    [DataField] public float FlopSpeed = 7f;
    [DataField] public float FlopRadius = 1.2f;
    [DataField] public TimeSpan FlopKnockdown = TimeSpan.FromSeconds(2);

    [DataField] public TimeSpan TossDuration = TimeSpan.FromSeconds(2.4);
    [DataField] public float TossFumbleChance = 0.2f;
    [DataField] public float TossHeal = 5f;
    [DataField] public float TossHelperRange = 2.5f;
    [DataField] public float ChampionMultiplier = 1.3f;
    [DataField] public TimeSpan ChampionTime = TimeSpan.FromSeconds(8);

    [DataField] public float LeapOver = 1.2f;
    [DataField] public TimeSpan LeapDuration = TimeSpan.FromSeconds(0.5);
    [DataField] public float LeapClipChance = 0.12f;
    [DataField] public TimeSpan LeapChainWindow = TimeSpan.FromSeconds(4);

    [DataField] public float BowlingRadius = 0.9f;

    [DataField] public TimeSpan BowlingKnockdown = TimeSpan.FromSeconds(1.5);

    [DataField] public int StrikeCount = 2;

    [ViewVariables, AutoNetworkedField] public EntityUid? Carrying;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastLift = TimeSpan.Zero;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastThrow = TimeSpan.Zero;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastSwing = TimeSpan.Zero;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastDizzy = TimeSpan.Zero;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastFlop = TimeSpan.Zero;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastToss = TimeSpan.Zero;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastLeap = TimeSpan.Zero;

    [ViewVariables] public TimeSpan CarryStart = TimeSpan.Zero;
    [ViewVariables] public TimeSpan SwingEnd = TimeSpan.Zero;
    [ViewVariables] public HashSet<EntityUid> SwingHits = new();
    [ViewVariables] public bool Flopping;
    [ViewVariables] public EntityUid? TossTarget;
    [ViewVariables] public TimeSpan TossEnd = TimeSpan.Zero;
    [ViewVariables] public int TossBounce;
    [ViewVariables] public int TossHelpers;
    [ViewVariables] public System.Numerics.Vector2 LeapFrom;
    [ViewVariables] public System.Numerics.Vector2 LeapTo;
    [ViewVariables] public TimeSpan LeapEnd = TimeSpan.Zero;
    [ViewVariables] public EntityUid? LeapTarget;
    [ViewVariables] public bool LeapClip;
    [ViewVariables] public int LeapChain;
    [ViewVariables] public TimeSpan LastLeapLand = TimeSpan.Zero;
    [ViewVariables] public EntityUid? LastLeapTarget;

    [DataField] public SoundSpecifier UltMusic = new SoundPathSpecifier("/Audio/_BlackM/MeishoDoto/doto_ult.ogg");

    [DataField] public float UltFinaleRadius = 4f;
    [DataField] public float UltFinaleHeal = 10f;
    [DataField] public float UltFinaleBoost = 1.25f;
    [DataField] public TimeSpan UltFinaleBoostTime = TimeSpan.FromSeconds(8);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan LastUltimate = TimeSpan.Zero;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan UltimateEnd = TimeSpan.Zero;

    [ViewVariables] public int UltStage;

    [ViewVariables] public TimeSpan HitUntil = TimeSpan.Zero;
    [ViewVariables] public TimeSpan MovingUntil = TimeSpan.Zero;
    [ViewVariables] public System.Numerics.Vector2? LastPosition;
    [ViewVariables] public string? CurrentState;
    [ViewVariables] public float TripAccumulator;

    [ViewVariables] public bool Charging;
    [ViewVariables] public bool ChargeHit;
    [ViewVariables] public bool WasDown;
    [ViewVariables] public TimeSpan SadUntil = TimeSpan.Zero;
    [ViewVariables] public int PetStreak;
    [ViewVariables] public TimeSpan PetStreakStart = TimeSpan.Zero;
    [ViewVariables] public EntityUid? LastVictim;
    [ViewVariables] public TimeSpan LastVictimTime = TimeSpan.Zero;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class DotoSpeedBoostComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Multiplier = 1.2f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan ExpireTime = TimeSpan.Zero;
}
