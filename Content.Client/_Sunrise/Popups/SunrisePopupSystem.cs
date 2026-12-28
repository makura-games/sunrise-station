using System.Numerics;
using Content.Client.DoAfter;
using Content.Shared.GameTicking;
using Robust.Client;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.Replays.Playback;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Popups;

internal interface IPopupLayer
{
    int Priority { get; }
    bool HasContent { get; }
    void Draw(in OverlayDrawArgs args, Matrix3x2 matrix);
    void Clear();
}

/// <summary>
/// Один проход камеры для всех плашек. Слои размещаются в порядке приоритета.
/// </summary>
public sealed partial class SunrisePopupSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IReplayPlaybackManager _replay = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    internal readonly List<IPopupLayer> Layers = new();
    internal SunriseFloatingPopupOverlay Overlay { get; private set; } = default!;

    internal void Register(IPopupLayer layer)
    {
        Layers.Add(layer);
        Layers.Sort(static (a, b) => a.Priority.CompareTo(b.Priority));
    }

    internal DoAfterOverlay? DoAfterBars =>
        _overlays.TryGetOverlay<DoAfterOverlay>(out var bars) ? bars : null;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Clear());
        _client.RunLevelChanged += OnRunLevelChanged;
        _state.OnStateChanged += OnStateChanged;
        _replay.ReplayCheckpointReset += Clear;
        _replay.BeforeSetTick += Clear;
        _replay.AfterSetTick += Clear;
        _replay.ReplayPlaybackStopped += Clear;
        Overlay = new SunriseFloatingPopupOverlay(EntityManager, this, _config, _ui, _player);
        _overlays.AddOverlay(Overlay);
    }

    public override void Shutdown()
    {
        _client.RunLevelChanged -= OnRunLevelChanged;
        _state.OnStateChanged -= OnStateChanged;
        _replay.ReplayCheckpointReset -= Clear;
        _replay.BeforeSetTick -= Clear;
        _replay.AfterSetTick -= Clear;
        _replay.ReplayPlaybackStopped -= Clear;
        _overlays.RemoveOverlay<SunriseFloatingPopupOverlay>();
        base.Shutdown();
    }

    private void Clear()
    {
        foreach (var layer in Layers)
            layer.Clear();
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel is not (ClientRunLevel.InGame or ClientRunLevel.SinglePlayerGame))
            Clear();
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        Clear();
    }

    /// <summary>
    /// Возвращает текущую позицию источника только на указанной карте, исключая удалённые и вышедшие из PVS сущности.
    /// </summary>
    public bool TryGetSourcePosition(EntityUid source, MapId map, out MapCoordinates position)
    {
        position = default;
        if (TerminatingOrDeleted(source) ||
            !_xformQuery.TryGetComponent(source, out var transform) ||
            transform.MapID == MapId.Nullspace ||
            transform.MapID != map ||
            !_metaQuery.TryGetComponent(source, out var metadata) ||
            (metadata.Flags & MetaDataFlags.Detached) != 0)
            return false;

        position = _transform.GetMapCoordinates(source, transform);
        return true;
    }
}
