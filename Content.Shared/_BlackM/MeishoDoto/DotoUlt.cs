using System.Numerics;

namespace Content.Shared._BlackM.MeishoDoto;

public enum DotoUltFacing : byte
{
    South,
    North,
    East,
    West,
}

public struct DotoUltPose
{
    public string State;

    public float StateStart;

    public Vector2 Offset;

    public float Height;
    public Vector2 Scale;
    public DotoUltFacing Facing;

    public int Section;
}

public static class DotoUlt
{
    public const float Bpm = 129f;
    public const float Beat = 60f / Bpm;
    public const float Downbeat = 0.56f;

    public const float Intro = 0f;
    public const float Burst = 0.56f;
    public const float PointPose = 1.5f;
    public const float RunStart = 2.42f;
    public const float RunEnd = 5.9f;
    public const float LeapLand = 6.25f;
    public const float StepStart = 6.25f;
    public const float CheerStart = 7.99f;
    public const float TwirlStart = 9.85f;
    public const float HopStart = 13.56f;
    public const float CrouchStart = 14.95f;
    public const float JumpStart = 15.42f;
    public const float JumpPeak = 15.9f;
    public const float FinaleLand = 16.35f;
    public const float VictoryStart = 16.6f;
    public const float BowStart = 17.28f;
    public const float Total = 18.9f;

    public const float JumpHeight = 1.7f;
    public const float RunRadius = 1.6f;

    private static readonly Vector2[] RunPoints =
    {
        new(0f, -1f), new(0.7f, -0.7f), new(1f, 0f), new(0.7f, 0.7f),
        new(0f, 1f), new(-0.7f, 0.7f), new(-1f, 0f), new(-0.7f, -0.7f),
    };

    public static float Elapsed(DotoVisualsComponent comp, TimeSpan now)
    {
        return (float) (now - comp.LastUltimate).TotalSeconds;
    }

    public static bool Active(DotoVisualsComponent comp, TimeSpan now)
    {
        if (comp.LastUltimate == TimeSpan.Zero || comp.UltimateEnd != TimeSpan.Zero)
            return false;

        var t = Elapsed(comp, now);
        return t >= 0f && t < Total;
    }

    public static bool Locked(DotoVisualsComponent comp, TimeSpan now)
    {
        return Active(comp, now);
    }

    public static float SpeedMultiplier(DotoVisualsComponent comp, TimeSpan now)
    {
        return Active(comp, now) ? 0f : 1f;
    }

    public static float BeatPhase(float t)
    {
        var b = (t - Downbeat) / Beat;
        return b - MathF.Floor(b);
    }

    public static int BeatIndex(float t)
    {
        return (int) MathF.Floor((t - Downbeat) / Beat);
    }

    public static int Section(float t)
    {
        if (t < Burst) return 0;
        if (t < RunStart) return 1;
        if (t < StepStart) return 2;
        if (t < CheerStart) return 3;
        if (t < TwirlStart) return 4;
        if (t < HopStart) return 5;
        if (t < CrouchStart) return 6;
        if (t < FinaleLand) return 7;
        if (t < BowStart) return 8;
        return 9;
    }

    private static float Clamp01(float x) => Math.Clamp(x, 0f, 1f);
    private static float Smooth(float x) { x = Clamp01(x); return x * x * (3f - 2f * x); }

    private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float u)
    {
        var u2 = u * u;
        var u3 = u2 * u;
        return 0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
    }

    private static DotoUltFacing FacingOf(Vector2 v, DotoUltFacing fallback)
    {
        if (v.LengthSquared() < 1e-6f)
            return fallback;
        if (MathF.Abs(v.X) > MathF.Abs(v.Y) * 0.8f)
            return v.X > 0 ? DotoUltFacing.East : DotoUltFacing.West;
        return v.Y > 0 ? DotoUltFacing.North : DotoUltFacing.South;
    }

    public static Vector2 RunPath(float u)
    {
        var n = RunPoints.Length;
        u = (u % 1f + 1f) % 1f * n;
        var i = (int) MathF.Floor(u);
        var f = u - i;
        return CatmullRom(RunPoints[(i - 1 + n) % n], RunPoints[i % n], RunPoints[(i + 1) % n], RunPoints[(i + 2) % n], f) * RunRadius;
    }

    public static Vector2 EightPath(float u)
    {
        var a = u * MathF.Tau;
        return new Vector2(MathF.Sin(a) * 1.25f, MathF.Sin(a) * MathF.Cos(a) * 0.9f);
    }

    private static Vector2 Squash(float k)
    {
        return new Vector2(1f - 0.18f * k, 1f + 0.22f * k);
    }

    public static DotoUltPose Sample(float t)
    {
        var p = new DotoUltPose
        {
            State = "doto",
            StateStart = 0f,
            Offset = Vector2.Zero,
            Height = 0f,
            Scale = Vector2.One,
            Facing = DotoUltFacing.South,
            Section = Section(t),
        };

        if (t < Burst)
        {
            p.State = "doto_ult_charge";
            p.Scale = Squash(-0.6f * Smooth(t / Burst));
            return p;
        }

        if (t < PointPose)
        {
            var k = (t - Burst) / 0.45f;
            p.State = "doto_cheer";
            p.StateStart = Burst;
            p.Height = k < 1f ? 0.45f * MathF.Sin(k * MathF.PI) : 0f;
            p.Scale = k < 0.25f ? Squash(1f - k * 4f) : k < 1f ? Squash(0.4f * (1f - k)) : Squash(k < 1.3f ? -0.5f * (1.3f - k) / 0.3f : 0f);
            return p;
        }

        if (t < RunStart)
        {
            p.State = "doto_happy";
            p.StateStart = PointPose;
            p.Scale = Squash(0.08f * MathF.Sin((t - PointPose) * MathF.Tau / Beat));
            return p;
        }

        if (t < RunEnd)
        {
            var u = (t - RunStart) / (RunEnd - RunStart);
            var ease = 0.12f;
            Vector2 pos, vel;
            if (u < ease)
            {
                var k = Smooth(u / ease);
                pos = Vector2.Lerp(Vector2.Zero, RunPath(0f), k);
                vel = RunPath(0f);
            }
            else
            {
                var lap = (u - ease) / (1f - ease) * 1.0f;
                pos = RunPath(lap);
                vel = RunPath(lap + 0.01f) - pos;
            }

            p.State = "doto_ult_run";
            p.StateStart = RunStart;
            p.Offset = pos;
            p.Facing = FacingOf(vel, DotoUltFacing.South);
            p.Height = 0.06f * MathF.Abs(MathF.Sin((t - RunStart) * MathF.PI / (Beat * 0.5f)));
            return p;
        }

        if (t < LeapLand)
        {
            var k = (t - RunEnd) / (LeapLand - RunEnd);
            var from = RunPath(1f);
            p.State = "doto_leap";
            p.StateStart = RunEnd;
            p.Offset = Vector2.Lerp(from, Vector2.Zero, Smooth(k));
            p.Height = 0.9f * MathF.Sin(k * MathF.PI);
            p.Facing = FacingOf(-from, DotoUltFacing.South);
            p.Scale = Squash(0.5f * MathF.Cos(k * MathF.PI));
            return p;
        }

        if (t < CheerStart)
        {
            var b = (t - StepStart) / Beat;
            var i = (int) MathF.Floor(b);
            var f = b - i;
            var side = (i % 2 == 0) ? 1f : -1f;
            var landing = MathF.Max(0f, 1f - (t - LeapLand) / 0.25f);
            p.State = "doto_happy";
            p.StateStart = StepStart;
            p.Offset = new Vector2(side * 0.32f * Smooth(f * 2f) - side * 0.32f * Smooth(f * 2f - 1f), 0f);
            p.Facing = side > 0 ? DotoUltFacing.East : DotoUltFacing.West;
            p.Height = 0.08f * MathF.Sin(Clamp01(f * 2f) * MathF.PI);
            p.Scale = landing > 0f ? Squash(-0.7f * landing) : Squash(0.1f * MathF.Sin(f * MathF.Tau));
            return p;
        }

        if (t < TwirlStart)
        {
            var f = BeatPhase(t);
            p.State = "doto_cheer";
            p.StateStart = CheerStart;
            p.Height = 0.18f * MathF.Sin(f * MathF.PI);
            p.Scale = f < 0.15f ? Squash(-0.5f * (1f - f / 0.15f)) : Squash(0.15f * MathF.Sin(f * MathF.PI));
            return p;
        }

        if (t < HopStart)
        {
            var u = (t - TwirlStart) / (HopStart - TwirlStart);
            var e = Smooth(u * 6f) * (1f - Smooth(u * 6f - 5f));
            p.State = "doto_fluster";
            p.StateStart = TwirlStart;
            p.Offset = EightPath(u) * e;

            var spin = (int) MathF.Floor((t - TwirlStart) / (Beat * 0.25f)) % 4;
            p.Facing = spin switch
            {
                0 => DotoUltFacing.South,
                1 => DotoUltFacing.East,
                2 => DotoUltFacing.North,
                _ => DotoUltFacing.West,
            };
            p.Height = 0.05f * MathF.Abs(MathF.Sin((t - TwirlStart) * MathF.PI / Beat));
            return p;
        }

        if (t < CrouchStart)
        {
            var f = BeatPhase(t);
            var i = BeatIndex(t);
            p.State = "doto_happy";
            p.StateStart = HopStart;
            p.Height = 0.32f * MathF.Sin(f * MathF.PI);
            p.Facing = (i % 4) switch
            {
                0 => DotoUltFacing.East,
                2 => DotoUltFacing.West,
                _ => DotoUltFacing.South,
            };
            p.Scale = f < 0.12f ? Squash(-0.6f * (1f - f / 0.12f)) : Squash(0.35f * MathF.Sin(f * MathF.PI));
            return p;
        }

        if (t < JumpStart)
        {
            var k = (t - CrouchStart) / (JumpStart - CrouchStart);
            p.State = "doto_ult_charge";
            p.StateStart = CrouchStart;
            p.Scale = Squash(-0.9f * Smooth(k));
            return p;
        }

        if (t < FinaleLand)
        {
            var k = (t - JumpStart) / (FinaleLand - JumpStart);
            var up = (JumpPeak - JumpStart) / (FinaleLand - JumpStart);
            float h;
            if (k < up)
            {
                var a = k / up;
                h = 1f - (1f - a) * (1f - a);
            }
            else
            {
                var a = (k - up) / (1f - up);
                h = 1f - a * a;
            }

            p.State = "doto_ult_finale";
            p.StateStart = JumpStart;
            p.Height = JumpHeight * h;
            p.Scale = Squash(k < up ? 0.9f * (1f - k / up) : 0.6f * ((k - up) / (1f - up)));
            return p;
        }

        if (t < VictoryStart)
        {
            var k = (t - FinaleLand) / (VictoryStart - FinaleLand);
            p.State = "doto_charge";
            p.StateStart = FinaleLand;
            p.Scale = Squash(-1f * (1f - Smooth(k)));
            return p;
        }

        if (t < BowStart)
        {
            p.State = "doto_cheer";
            p.StateStart = VictoryStart;
            var k = (t - VictoryStart) / 0.3f;
            p.Height = k < 1f ? 0.2f * MathF.Sin(k * MathF.PI) : 0f;
            p.Scale = k < 1f ? Squash(0.3f * MathF.Sin(k * MathF.PI)) : Vector2.One;
            return p;
        }

        p.State = "doto_bow";
        p.StateStart = BowStart;
        return p;
    }
}
