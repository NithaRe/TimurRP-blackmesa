using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._BlackM.Combine;

public sealed class CombineVisorOverlay : Overlay
{
    public Color Tint { get; set; }

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public CombineVisorOverlay()
    {
        ZIndex = 5;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        args.ScreenHandle.DrawRect(args.ViewportBounds, Tint.WithAlpha(0.12f));
    }
}
