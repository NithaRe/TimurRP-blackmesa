using System.Numerics;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;

namespace Content.Client._BlackM.Weapons.Crosshair;

public sealed class GunCrosshairOverlay : Overlay
{
    private const float Gap = 3f;
    private const float TickLength = 5f;
    private const float ArcGap = 4f;
    private const float TextGap = 5f;

    private const float ConeStartTiles = 0.6f;
    private const float ConeEndPadding = 2f;
    private const float ConeAlpha = 0.38f;
    private const float ConeShadowAlpha = 0.22f;
    private const float ConeFadeIn = 0.35f;
    private const float ConeFadeOut = 0.12f;
    private const int ConeSegments = 14;

    private const int MinSegments = 24;
    private const int MaxSegments = 96;

    private const float BlockedAlpha = 0.45f;

    private static readonly Color OutlineColor = Color.Black.WithAlpha(0.4f);
    private static readonly Color ArcBackColor = Color.White.WithAlpha(0.1f);
    private static readonly Color LowAmmoColor = new(1f, 0.76f, 0.36f, 0.9f);
    private static readonly Color NoAmmoColor = new(1f, 0.42f, 0.38f, 0.9f);

    private readonly IInputManager _input;
    private readonly GunCrosshairSystem _sys;
    private readonly Font _font;

    private readonly UIBox2[] _boxes = new UIBox2[5];
    private readonly Vector2[] _verts = new Vector2[MaxSegments * 6];

    private int _cachedAmmo = int.MinValue;
    private string _ammoText = string.Empty;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public GunCrosshairOverlay(IInputManager input, IResourceCache cache, GunCrosshairSystem sys)
    {
        _input = input;
        _sys = sys;
        _font = cache.GetFont("/Fonts/_BlackM/Tektur-Regular.ttf", 8);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _sys.CrosshairVisible && base.BeforeDraw(in args);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_sys.Map != args.MapId)
            return;

        var mouse = _input.MouseScreenPosition;
        if (!mouse.IsValid)
            return;

        var handle = args.ScreenHandle;
        var uiScale = (args.ViewportControl as Control)?.UIScale ?? 1f;
        var scale = Math.Clamp(uiScale, 1f, 2f);
        var px = MathF.Max(1f, MathF.Round(scale));

        var alpha = _sys.Alpha;
        if (_sys.Blocked && !_sys.Empty)
            alpha *= BlockedAlpha;

        var center = new Vector2(MathF.Round(mouse.Position.X), MathF.Round(mouse.Position.Y));

        var gap = MathF.Round(Gap * scale);
        var length = MathF.Round(TickLength * scale);

        DrawCone(handle, center, gap + length + ConeEndPadding * scale, alpha);
        var half = MathF.Floor(px / 2f);

        _boxes[0] = UIBox2.FromDimensions(center.X - half, center.Y - gap - length, px, length);
        _boxes[1] = UIBox2.FromDimensions(center.X - half, center.Y + gap, px, length);
        _boxes[2] = UIBox2.FromDimensions(center.X - gap - length, center.Y - half, length, px);
        _boxes[3] = UIBox2.FromDimensions(center.X + gap, center.Y - half, length, px);
        _boxes[4] = UIBox2.FromDimensions(center.X - half, center.Y - half, px, px);

        var outline = Fade(OutlineColor, alpha);
        var color = Fade(_sys.CurrentColor, alpha);

        foreach (var box in _boxes)
            handle.DrawRect(new UIBox2(box.Left - 1f, box.Top - 1f, box.Right + 1f, box.Bottom + 1f), outline);
        foreach (var box in _boxes)
            handle.DrawRect(box, color);

        var outer = gap + length;

        if (_sys.ShowCooldown)
        {
            var radius = outer + ArcGap * scale;
            DrawArc(handle, center, radius, px, 1f, Fade(ArcBackColor, alpha));
            DrawArc(handle, center, radius, px, _sys.CooldownProgress, color);
            outer = radius;
        }

        DrawAmmo(handle, center, MathF.Min(outer, 32f * scale) + TextGap * scale, alpha);
    }

    private void DrawCone(DrawingHandleScreen handle, Vector2 cursor, float endPadding, float alpha)
    {
        var theta = _sys.SpreadAngle;
        if (theta <= 0f)
            return;

        var origin = _sys.OriginScreen;
        var dir = cursor - origin;
        var dist = dir.Length();

        var start = ConeStartTiles * _sys.PixelsPerTile;
        var end = dist - endPadding;
        if (end - start < 8f)
            return;

        dir /= dist;
        var color = _sys.CurrentColor;
        var shadow = Color.Black;

        for (var side = -1; side <= 1; side += 2)
        {
            var (sin, cos) = MathF.SinCos(theta * side);
            var edge = new Vector2(dir.X * cos - dir.Y * sin, dir.X * sin + dir.Y * cos);

            for (var i = 0; i < ConeSegments; i++)
            {
                var t0 = (float) i / ConeSegments;
                var t1 = (float) (i + 1) / ConeSegments;
                var fade = ConeFade((t0 + t1) * 0.5f) * alpha;
                if (fade <= 0.005f)
                    continue;

                var a = origin + edge * (start + (end - start) * t0);
                var b = origin + edge * (start + (end - start) * t1);

                handle.DrawLine(a + Vector2.One, b + Vector2.One, shadow.WithAlpha(ConeShadowAlpha * fade));
                handle.DrawLine(a, b, color.WithAlpha(color.A * ConeAlpha * fade));
            }
        }
    }

    private static float ConeFade(float t)
    {
        var fadeIn = Smooth(Math.Clamp(t / ConeFadeIn, 0f, 1f));
        var fadeOut = Smooth(Math.Clamp((1f - t) / ConeFadeOut, 0f, 1f));
        return fadeIn * MathF.Max(fadeOut, 0.35f);
    }

    private static float Smooth(float x) => x * x * (3f - 2f * x);

    private void DrawArc(DrawingHandleScreen handle, Vector2 center, float radius, float thickness, float progress, Color color)
    {
        if (progress <= 0f)
            return;

        var total = Math.Clamp((int) (MathF.Tau * radius / 4f), MinSegments, MaxSegments);
        var segments = Math.Max(1, (int) MathF.Ceiling(total * progress));
        var sweep = MathF.Tau * progress;
        var start = -MathF.PI / 2f;
        var inner = radius - thickness / 2f;
        var outerR = radius + thickness / 2f;
        var n = 0;

        for (var i = 0; i < segments; i++)
        {
            var a0 = start + sweep * i / segments;
            var a1 = start + sweep * (i + 1) / segments;
            var i0 = Point(center, inner, a0);
            var o0 = Point(center, outerR, a0);
            var i1 = Point(center, inner, a1);
            var o1 = Point(center, outerR, a1);

            _verts[n++] = i0;
            _verts[n++] = o0;
            _verts[n++] = o1;
            _verts[n++] = i0;
            _verts[n++] = o1;
            _verts[n++] = i1;
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _verts.AsSpan(0, n), color);
    }

    private void DrawAmmo(DrawingHandleScreen handle, Vector2 center, float offset, float alpha)
    {
        var capacity = _sys.Capacity;
        var ammo = _sys.Ammo;
        if (capacity <= 0 || ammo > Math.Max(1, capacity / 4))
            return;

        if (ammo != _cachedAmmo)
        {
            _cachedAmmo = ammo;
            _ammoText = ammo.ToString();
        }

        var color = ammo <= 0 ? NoAmmoColor : LowAmmoColor;
        var pos = new Vector2(MathF.Round(center.X + offset), MathF.Round(center.Y - _font.GetLineHeight(1f) / 2f));

        handle.DrawString(_font, pos + Vector2.One, _ammoText, 1f, Fade(OutlineColor, alpha));
        handle.DrawString(_font, pos, _ammoText, 1f, Fade(color, alpha));
    }

    private static Vector2 Point(Vector2 center, float radius, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return center + new Vector2(cos, sin) * radius;
    }

    private static Color Fade(Color color, float alpha) => color.WithAlpha(color.A * alpha);
}
