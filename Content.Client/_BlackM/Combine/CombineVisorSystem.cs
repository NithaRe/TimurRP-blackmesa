using Content.Shared._BlackM.Combine;
using Content.Shared.Inventory;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Client._BlackM.Combine;

public sealed partial class CombineVisorSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private InventorySystem _inventory = default!;

    private CombineVisorOverlay? _overlay;

    public override void Shutdown()
    {
        HideOverlay();
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_player.LocalEntity is not { } player
            || !_inventory.TryGetSlotEntity(player, "head", out var helmet)
            || !TryComp<CombineVisorComponent>(helmet, out var visor))
        {
            HideOverlay();
            return;
        }

        if (_overlay == null)
        {
            _overlay = new CombineVisorOverlay { Tint = visor.Tint };
            _overlayMan.AddOverlay(_overlay);
            return;
        }

        _overlay.Tint = visor.Tint;
    }

    private void HideOverlay()
    {
        if (_overlay == null)
            return;

        _overlayMan.RemoveOverlay(_overlay);
        _overlay = null;
    }
}
