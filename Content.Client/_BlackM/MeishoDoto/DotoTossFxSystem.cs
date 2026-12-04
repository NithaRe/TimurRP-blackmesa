using System.Numerics;
using Content.Shared._BlackM.MeishoDoto;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;
using DrawDepthTag = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._BlackM.MeishoDoto;

public sealed class DotoTossFxSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DotoTossedComponent, ComponentRemove>(OnRemove);
    }

    private void OnRemove(Entity<DotoTossedComponent> ent, ref ComponentRemove args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var comp = ent.Comp;
        if (comp.OrigOffset is { } off)
            _sprite.SetOffset((ent.Owner, sprite), off);
        if (comp.OrigScale is { } scale)
            _sprite.SetScale((ent.Owner, sprite), scale);
        if (comp.OrigDrawDepth is { } depth)
            _sprite.SetDrawDepth((ent.Owner, sprite), depth);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DotoTossedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var comp, out var sprite))
        {
            comp.OrigOffset ??= sprite.Offset;
            comp.OrigDrawDepth ??= sprite.DrawDepth;

            var baseOffset = comp.OrigOffset.Value;
            var t = (float) (now - comp.Start).TotalSeconds;
            var dur = MathF.Max((float) comp.Duration.TotalSeconds, 0.01f);
            var k = Math.Clamp(t / dur, 0f, 1f);
            var ent = (uid, sprite);

            switch (comp.Mode)
            {
                case DotoTossMode.Held:
                {
                    var wobble = 0.04f * MathF.Sin(t * 9f);
                    _sprite.SetOffset(ent, baseOffset + new Vector2(0f, DotoTossedComponent.HeldHeight + wobble));
                    _sprite.SetDrawDepth(ent, (int) DrawDepthTag.OverMobs);
                    break;
                }
                case DotoTossMode.Orbit:
                {
                    var a = MathF.PI * 2f * DotoTossedComponent.OrbitTurns * k - MathF.PI / 2f;
                    var r = DotoTossedComponent.OrbitRadius;
                    _sprite.SetOffset(ent, baseOffset + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r + 0.35f));
                    _sprite.SetDrawDepth(ent, (int) DrawDepthTag.OverMobs);
                    break;
                }
                case DotoTossMode.Airborne:
                {
                    var f = (k * comp.Bounces) % 1f;
                    if (k >= 1f)
                        f = 0f;
                    var y = comp.Height * 4f * f * (1f - f);
                    _sprite.SetOffset(ent, baseOffset + new Vector2(0f, y));
                    _sprite.SetDrawDepth(ent, y > 0.1f ? (int) DrawDepthTag.OverMobs : comp.OrigDrawDepth.Value);
                    break;
                }
                case DotoTossMode.Flattened:
                {
                    comp.OrigScale ??= sprite.Scale;
                    var s0 = comp.OrigScale.Value;
                    float a;
                    if (k < 0.08f)
                        a = k / 0.08f;
                    else if (k < 0.75f)
                        a = 1f;
                    else
                    {
                        var e = (k - 0.75f) / 0.25f;
                        a = (1f - e) * MathF.Cos(e * MathF.PI * 1.5f);
                    }
                    var sx = 1f + 0.4f * a;
                    var sy = 1f - 0.65f * a;
                    _sprite.SetScale(ent, new Vector2(s0.X * sx, s0.Y * sy));
                    _sprite.SetOffset(ent, baseOffset - new Vector2(0f, (1f - sy) * 0.5f));
                    _sprite.SetDrawDepth(ent, comp.OrigDrawDepth.Value);
                    break;
                }
            }
        }
    }
}
