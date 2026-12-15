using Content.Shared._Sunrise.Lathe;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Lathe;

public sealed partial class SunriseLatheProgressSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new SunriseLatheProgressOverlay(
            EntityManager,
            EntityManager.System<SpriteSystem>(),
            _timing,
            _prototype));
    }

    public override void Shutdown()
    {
        _overlay.RemoveOverlay<SunriseLatheProgressOverlay>();
        base.Shutdown();
    }
}
