using System;
using System.Numerics;
using Content.Shared._BlackM.MeishoDoto;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client._BlackM.MeishoDoto;

public sealed class DotoShowOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";

    private const float Px = 1f / 32f;
    private const float BeamHeight = 3.6f;
    private const float BeamTop = 0.22f;
    private const float BeamBottom = 0.78f;
    private const int Bulbs = 20;

    private static readonly Color BulbOff = Color.FromHex("#3A2A1C");
    private static readonly Color Shade = Color.FromHex("#1B1430");
    private static readonly Color ShadowColor = Color.FromHex("#120C1E");

    private readonly DotoUltimateFxSystem _fx;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpace;

    public DotoShowOverlay(DotoUltimateFxSystem fx)
    {
        _fx = fx;
        _shader = IoCManager.Resolve<IPrototypeManager>().Index(Unshaded).Instance();
        ZIndex = 6;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _fx.Sessions.Count > 0 || _fx.Rings.Count > 0 || _fx.Particles.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var eyeRot = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var bounds = args.WorldAABB.Enlarged(6f);
        var map = args.MapId;
        var time = _fx.Time;

        handle.UseShader(_shader);

        if (args.Space == OverlaySpace.WorldSpaceBelowEntities)
        {
            foreach (var s in _fx.Sessions)
            {
                if (s.Map != map || !bounds.Contains(s.Anchor))
                    continue;

                SetFrame(handle, s.Feet, eyeRot);
                DrawGlory(handle, s, time);
                DrawPool(handle, s);
                DrawShadow(handle, s);

                SetFrame(handle, s.Anchor, eyeRot);
                DrawMarquee(handle, s);
            }

            foreach (var r in _fx.Rings)
            {
                if (r.Map != map || !bounds.Contains(r.Pos))
                    continue;
                SetFrame(handle, r.Pos, eyeRot);
                DrawRing(handle, r);
            }

            DrawParticles(handle, map, bounds, eyeRot, time, true);
        }
        else
        {
            foreach (var s in _fx.Sessions)
            {
                if (s.Map != map || !bounds.Contains(s.Anchor) || s.Beam <= 0.01f)
                    continue;
                SetFrame(handle, s.Feet, eyeRot);
                DrawBeam(handle, s, time);
            }

            DrawParticles(handle, map, bounds, eyeRot, time, false);
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private static void SetFrame(DrawingHandleWorld handle, Vector2 origin, Angle eyeRot)
    {
        var snapped = eyeRot == Angle.Zero ? Snap(origin) : origin;
        handle.SetTransform(Matrix3Helpers.CreateTransform(snapped, -eyeRot));
    }

    private static Vector2 Snap(Vector2 v)
    {
        return new Vector2(MathF.Round(v.X / Px) * Px, MathF.Round(v.Y / Px) * Px);
    }

    private static void Pixel(DrawingHandleWorld handle, int x, int y, Color color, int w = 1, int h = 1)
    {
        handle.DrawRect(new Box2(x * Px, y * Px, (x + w) * Px, (y + h) * Px), color);
    }

    private static readonly float[] Bayer =
    {
        0f / 16, 8f / 16, 2f / 16, 10f / 16,
        12f / 16, 4f / 16, 14f / 16, 6f / 16,
        3f / 16, 11f / 16, 1f / 16, 9f / 16,
        15f / 16, 7f / 16, 13f / 16, 5f / 16,
    };

    private static bool Dither(int x, int y, float level)
    {
        return level > Bayer[((y & 3) << 2) | (x & 3)];
    }

    private static void DrawBeam(DrawingHandleWorld handle, DotoUltSession s, float time)
    {
        var color = s.BeamColor;
        var total = (int) (BeamHeight / Px);
        const int band = 2;

        for (var y = 0; y < total; y += band)
        {
            var k = y / (float) total;
            var half = (int) MathF.Round((BeamBottom + (BeamTop - BeamBottom) * k) / Px);
            var fade = k < 0.85f ? 1f : 1f - (k - 0.85f) / 0.15f;
            var a = s.Beam * fade * (0.10f + 0.06f * (1f - k));

            Pixel(handle, -half, y, color.WithAlpha(a * 0.55f), half * 2, band);

            var core = half * 2 / 3;
            Pixel(handle, -core, y, color.WithAlpha(a * 0.7f), core * 2, band);

            Pixel(handle, -half, y, color.WithAlpha(a * 1.4f), 1, band);
            Pixel(handle, half - 1, y, color.WithAlpha(a * 1.4f), 1, band);
        }

        var pulse = 1f - DotoUlt.BeatPhase(s.T);
        for (var i = 0; i < 16; i++)
        {
            var seed = i * 7 + 3;
            var speed = 0.25f + 0.2f * (DotoUltimateFxSystem.Hash(seed, 5) * 0.5f + 0.5f);
            var v = (DotoUltimateFxSystem.Hash(seed, 9) * 0.5f + 0.5f - time * speed / BeamHeight) % 1f;
            if (v < 0f)
                v += 1f;
            var y = v * BeamHeight * 0.92f;
            var k = y / BeamHeight;
            var half = BeamBottom + (BeamTop - BeamBottom) * k;
            var x = DotoUltimateFxSystem.Hash(seed, 13) * half * 0.85f
                    + DotoUltimateFxSystem.Noise(time * 0.8f + i, 21) * 0.06f;
            var twinkle = 0.45f + 0.55f * MathF.Abs(MathF.Sin(time * 3f + i * 1.7f));
            var c = Color.InterpolateBetween(s.BeamColor, Color.White, 0.6f)
                .WithAlpha(s.Beam * twinkle * (0.55f + 0.45f * pulse));
            var px = (int) MathF.Round(x / Px);
            var py = (int) MathF.Round(y / Px);
            Pixel(handle, px, py, c);

            if (i % 4 == 0 && twinkle > 0.8f)
            {
                var dim = c.WithAlpha(c.A * 0.5f);
                Pixel(handle, px - 1, py, dim);
                Pixel(handle, px + 1, py, dim);
                Pixel(handle, px, py - 1, dim);
                Pixel(handle, px, py + 1, dim);
            }
        }
    }

    private static void DrawPool(DrawingHandleWorld handle, DotoUltSession s)
    {
        if (s.Beam <= 0.01f)
            return;

        var rx = (int) (BeamBottom / Px) + 2;
        var ry = rx / 2 - 2;
        var color = s.BeamColor;
        for (var y = -ry; y <= ry; y++)
        {
            for (var x = -rx; x <= rx; x++)
            {
                var d = (x * x) / (float) (rx * rx) + (y * y) / (float) (ry * ry);
                if (d > 1f)
                    continue;
                var level = (1f - d) * 1.6f * s.Beam;
                if (!Dither(x, y, level))
                    continue;
                var bright = d < 0.35f;
                Pixel(handle, x, y, color.WithAlpha(bright ? 0.32f * s.Beam : 0.2f * s.Beam));
            }
        }
    }

    private static void DrawGlory(DrawingHandleWorld handle, DotoUltSession s, float time)
    {
        if (s.Glory <= 0.01f)
            return;

        const int rays = 12;
        var cy = 0.55f + s.Pose.Height;
        var length = 1.1f + 1.3f * s.Glory;
        var spin = time * 0.6f;
        var gold = DotoUltimateFxSystem.Gold;
        var pale = DotoUltimateFxSystem.PaleGold;

        for (var i = 0; i < rays; i++)
        {
            var a = spin + MathF.Tau * i / rays;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var normal = new Vector2(-dir.Y, dir.X);
            var c = (i % 2 == 0 ? gold : pale).WithAlpha(0.28f * s.Glory);
            var len = length * (i % 2 == 0 ? 1f : 0.7f);

            for (var r = 0.45f; r < len; r += Px)
            {
                var k = r / len;
                var width = (int) MathF.Max(1f, MathF.Round((1f + 4f * k) * (i % 2 == 0 ? 1f : 0.6f)));
                var alpha = c.A * (1f - k * k);
                var center = dir * r + new Vector2(0f, cy);
                for (var w = -width / 2; w <= width / 2; w++)
                {
                    var p = center + normal * (w * Px);
                    var x = (int) MathF.Round(p.X / Px);
                    var y = (int) MathF.Round(p.Y / Px);
                    if (!Dither(x, y, 0.35f + 0.65f * (1f - k)))
                        continue;
                    Pixel(handle, x, y, c.WithAlpha(alpha));
                }
            }
        }
    }

    private static void DrawMarquee(DrawingHandleWorld handle, DotoUltSession s)
    {
        if (s.Marquee <= 0.01f)
            return;

        var radius = (DotoUlt.RunRadius + 0.55f) * s.Stage;
        var beat = DotoUlt.BeatIndex(s.T);
        var phase = DotoUlt.BeatPhase(s.T);
        var allOn = s.T >= DotoUlt.FinaleLand;
        var gold = DotoUltimateFxSystem.Gold;
        var pink = DotoUltimateFxSystem.Pink;

        var steps = (int) (MathF.Tau * radius / Px);
        for (var i = 0; i < steps; i += 3)
        {
            var a = MathF.Tau * i / steps;
            var x = (int) MathF.Round(MathF.Cos(a) * radius / Px);
            var y = (int) MathF.Round(MathF.Sin(a) * radius / Px);
            Pixel(handle, x, y, gold.WithAlpha(0.22f * s.Marquee));
        }

        for (var i = 0; i < Bulbs; i++)
        {
            var a = MathF.Tau * i / Bulbs + 0.15f * s.T;
            var x = (int) MathF.Round(MathF.Cos(a) * radius / Px);
            var y = (int) MathF.Round(MathF.Sin(a) * radius / Px);
            var on = allOn || (i + beat) % 3 == 0;
            var color = (i + beat) % 2 == 0 ? gold : pink;

            if (!on)
            {
                Pixel(handle, x - 1, y - 1, BulbOff.WithAlpha(0.7f * s.Marquee), 2, 2);
                continue;
            }

            var glow = allOn ? 1f : 1f - phase * 0.5f;

            var halo = color.WithAlpha(0.35f * glow * s.Marquee);
            Pixel(handle, x - 2, y - 1, halo, 1, 2);
            Pixel(handle, x + 1, y - 1, halo, 1, 2);
            Pixel(handle, x - 1, y - 2, halo, 2, 1);
            Pixel(handle, x - 1, y + 1, halo, 2, 1);
            Pixel(handle, x - 1, y - 1, color.WithAlpha(0.95f * s.Marquee), 2, 2);
            Pixel(handle, x - 1, y, Color.White.WithAlpha(0.9f * glow * s.Marquee));
        }
    }

    private static void DrawRing(DrawingHandleWorld handle, DotoShowRing r)
    {
        var k = r.Age / r.Life;

        var e = 1f - (1f - k) * (1f - k) * (1f - k);
        var radius = MathF.Max(0.15f, r.Radius * e);
        var alpha = (1f - k) * (r.Dashed ? 0.6f : 0.85f);
        var thick = r.Dashed ? 1 : Math.Max(1, (int) MathF.Round(4f * (1f - k)));

        var steps = Math.Max(16, (int) (MathF.Tau * radius / Px));
        for (var i = 0; i < steps; i++)
        {
            if (r.Dashed && (i / 3) % 2 == 1)
                continue;

            var a = MathF.Tau * i / steps;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            for (var t = 0; t < thick; t++)
            {
                var p = dir * (radius - t * Px);
                var x = (int) MathF.Round(p.X / Px);
                var y = (int) MathF.Round(p.Y / Px);
                var c = t == 0 ? Color.InterpolateBetween(r.Color, Color.White, 0.5f) : r.Color;
                Pixel(handle, x, y, c.WithAlpha(alpha * (1f - t / (float) (thick + 1))));
            }

            if (!r.Dashed)
            {
                for (var t = thick; t < thick + 5; t++)
                {
                    var p = dir * (radius - t * Px);
                    var x = (int) MathF.Round(p.X / Px);
                    var y = (int) MathF.Round(p.Y / Px);
                    if (Dither(x, y, (1f - (t - thick) / 5f) * 0.6f))
                        Pixel(handle, x, y, Shade.WithAlpha(0f) == Shade ? r.Color : r.Color.WithAlpha(alpha * 0.35f));
                }
            }
        }
    }

    private static void DrawShadow(DrawingHandleWorld handle, DotoUltSession s)
    {
        var pose = s.Pose;
        var k = Math.Clamp(1f - pose.Height / (DotoUlt.JumpHeight * 1.2f), 0.35f, 1f);
        var rx = Math.Max(3, (int) MathF.Round(11f * k * MathF.Abs(pose.Scale.X)));
        var ry = Math.Max(2, (int) MathF.Round(4f * k));
        var alpha = 0.18f + 0.22f * k;

        for (var y = -ry; y <= ry; y++)
        {
            for (var x = -rx; x <= rx; x++)
            {
                var d = (x * x) / (float) (rx * rx) + (y * y) / (float) (ry * ry);
                if (d > 1f)
                    continue;

                if (d > 0.55f && !Dither(x, y, (1f - d) * 2.2f))
                    continue;
                Pixel(handle, x, y, ShadowColor.WithAlpha(alpha));
            }
        }
    }

    private void DrawParticles(DrawingHandleWorld handle, MapId map, Box2 bounds, Angle eyeRot, float time, bool below)
    {
        foreach (var p in _fx.Particles)
        {
            var under = p.Kind == DotoShowParticleKind.Dust || p.Kind == DotoShowParticleKind.Flash;
            if (under != below || p.Map != map || !bounds.Contains(p.Pos))
                continue;

            SetFrame(handle, p.Pos, eyeRot);
            DrawParticle(handle, p, eyeRot, time);
        }
    }

    private static void DrawParticle(DrawingHandleWorld handle, DotoShowParticle p, Angle eyeRot, float time)
    {
        var k = Math.Clamp(p.Age / p.Life, 0f, 1f);
        var fade = 1f - k;

        switch (p.Kind)
        {
            case DotoShowParticleKind.Spark:
            {
                var hot = Color.InterpolateBetween(p.Color, Color.White, 0.55f);
                Pixel(handle, 0, 0, hot.WithAlpha(MathF.Min(1f, fade * 1.6f)));

                var v = eyeRot.RotateVec(p.Vel);
                var speed = v.Length();
                if (speed < 0.25f)
                    break;
                var dir = v / speed;
                var n = Math.Clamp((int) MathF.Round(speed * 0.045f / Px), 1, 5);
                for (var j = 1; j <= n; j++)
                {
                    var x = (int) MathF.Round(-dir.X * j);
                    var y = (int) MathF.Round(-dir.Y * j);
                    Pixel(handle, x, y, p.Color.WithAlpha(fade * (1f - j / (float) (n + 1))));
                }
                break;
            }

            case DotoShowParticleKind.Star:
            {
                var grow = MathF.Sin(k * MathF.PI);
                var twinkle = 0.75f + 0.25f * MathF.Sin(time * 22f + p.Seed * 40f);
                var arm = Math.Max(1, (int) MathF.Round(p.Size * grow * twinkle));
                var a = MathF.Min(1f, grow * 1.5f);

                Pixel(handle, 0, 0, Color.White.WithAlpha(a));
                for (var j = 1; j <= arm; j++)
                {
                    var c = p.Color.WithAlpha(a * (1f - (j - 1) / (float) (arm + 1)));
                    Pixel(handle, j, 0, c);
                    Pixel(handle, -j, 0, c);
                    Pixel(handle, 0, j, c);
                    Pixel(handle, 0, -j, c);
                }

                if (arm >= 3)
                {
                    var d = p.Color.WithAlpha(a * 0.45f);
                    Pixel(handle, 1, 1, d);
                    Pixel(handle, -1, 1, d);
                    Pixel(handle, 1, -1, d);
                    Pixel(handle, -1, -1, d);
                }
                break;
            }

            case DotoShowParticleKind.Dust:
            {
                var r = Math.Max(1, (int) MathF.Round(p.Size * (0.6f + 0.6f * k)));
                var off = (int) (p.Seed * 4f);
                var color = p.Color.WithAlpha(0.6f * fade);
                for (var y = -r; y <= r; y++)
                {
                    for (var x = -r; x <= r; x++)
                    {
                        var d2 = x * x + y * y;
                        if (d2 > r * r)
                            continue;
                        var level = fade * 1.3f * (1f - d2 / (float) (r * r + 1));
                        if (!Dither(x + off, y, level))
                            continue;
                        Pixel(handle, x, y, color);
                    }
                }
                break;
            }

            case DotoShowParticleKind.Confetti:
            {
                var flip = MathF.Sin(time * 9f + p.Seed * 30f);
                var sway = (int) MathF.Round(MathF.Sin(p.Age * 5f + p.Seed * 12f) * 2f);
                var a = MathF.Min(1f, fade * 3f);
                var c = (flip > 0f ? p.Color : Color.InterpolateBetween(p.Color, Color.Black, 0.25f)).WithAlpha(a);
                if (MathF.Abs(flip) < 0.35f)
                    Pixel(handle, sway, 0, c);
                else if (flip > 0f)
                    Pixel(handle, sway, 0, c, 2, 1);
                else
                    Pixel(handle, sway, 0, c, 1, 2);
                break;
            }

            case DotoShowParticleKind.Flash:
            {
                var e = 1f - fade * fade;
                var r = Math.Max(2, (int) (p.Size * (0.4f + 0.6f * e) / Px));
                var hot = Color.InterpolateBetween(p.Color, Color.White, 0.5f);

                for (var y = -r; y <= r; y += 2)
                {
                    for (var x = -r; x <= r; x += 2)
                    {
                        var d = (x * x + y * y) / (float) (r * r);
                        if (d > 1f)
                            continue;
                        if (!Dither(x >> 1, y >> 1, (1f - d) * fade * 1.3f))
                            continue;
                        Pixel(handle, x, y, (d < 0.25f ? hot : p.Color).WithAlpha(0.55f * fade), 2, 2);
                    }
                }
                break;
            }
        }
    }
}
