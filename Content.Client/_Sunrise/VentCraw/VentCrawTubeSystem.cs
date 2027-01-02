using Content.Client.SubFloor;
using Content.Shared._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.VentCraw;

public sealed partial class VentCrawTubeSystem : SharedVentTubeSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SubFloorHideSystem _subFloor = default!;

    private readonly Queue<VentCrawPort> _pending = new();
    private readonly HashSet<(EntityUid, AtmosPipeLayer, PipeDirection)> _visited = new();
    private readonly HashSet<EntityUid> _network = new();
    private GameTick _lastTick;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(AppearanceSystem));
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        if (!_subFloor.ShowVentPipe || _lastTick == _timing.CurTick)
            return;

        _lastTick = _timing.CurTick;
        _network.Clear();
        if (TryComp<BeingVentCrawComponent>(_player.LocalEntity, out var passenger) &&
            TryComp<VentCrawHolderComponent>(passenger.Holder, out var holder) &&
            TryGetCurrent(holder, out var start))
            CollectNetwork(start);

        _subFloor.UpdateVentPipes(_network);
    }

    /// <summary>Обходит только доступные пассажиру переходы в пределах видимости клиента.</summary>
    private void CollectNetwork(VentCrawPort start)
    {
        _visited.Clear();
        Enqueue(start);
        while (_pending.TryDequeue(out var port))
        {
            _network.Add(port.Tube.Owner);
            var links = GetLinks(port);
            for (var i = 0; i < PipeDirectionHelpers.PipeDirections; i++)
            {
                var direction = (PipeDirection) (1 << i);
                if ((links & direction) != 0 && TryGetNext(port, direction, out var neighbor))
                    Enqueue(neighbor);
            }
        }
    }

    private void Enqueue(VentCrawPort port)
    {
        // Только в коллекторе доступные выходы зависят от того, с какой стороны мы вошли.
        var inlet = port.Tube.Comp.Manifold ? port.Inlet : PipeDirection.None;
        if (_visited.Add((port.Tube.Owner, port.Layer, inlet)))
            _pending.Enqueue(port);
    }
}
