using Content.Client.Waypointer;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Waypointer;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Личный указатель скарабея к зарядному маяку со штатной стрелкой.
/// </summary>
public sealed partial class CogscarabRechargeOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly WaypointerOverlay _arrows;
    private readonly TransformSystem _transform;
    private static readonly ProtoId<WaypointerPrototype> RechargeWaypointer = "SunriseCogscarabRechargeWaypointer";

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public CogscarabRechargeOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<TransformSystem>();
        _arrows = new WaypointerOverlay();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } uid ||
            !_entities.TryGetComponent<TransformComponent>(uid, out var xform) || xform.MapID != args.MapId ||
            _entities.GetComponent<MetaDataComponent>(uid).EntityPaused ||
            !_entities.TryGetComponent<CogscarabRechargeGuidanceComponent>(uid, out var recharge) ||
            recharge.State != CogscarabGuidanceState.Tracking || recharge.Target.MapId != args.MapId)
            return;

        _arrows.DrawSunriseGuidanceArrow(args.WorldHandle, _prototypes.Index(RechargeWaypointer),
            _transform.GetRenderWorldPosition(uid), recharge.Target.Position);
    }
}
