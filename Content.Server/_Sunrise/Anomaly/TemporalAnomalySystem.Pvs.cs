using System.Numerics;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Movement.Components;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Anomaly;

public sealed partial class TemporalAnomalySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedPvsOverrideSystem _pvsOverrides = default!;
    [Dependency] private EntityQuery<TransformComponent> _pvsTransformQuery = default!;
    [Dependency] private EntityQuery<EyeComponent> _pvsEyeQuery = default!;
    [Dependency] private EntityQuery<ContentEyeComponent> _pvsContentEyeQuery = default!;

    private readonly List<FieldViewer> _fieldViewers = new();
    private readonly HashSet<ICommonSession> _desiredViewers = new();

    private readonly record struct FieldViewer(ICommonSession Session, MapId Map, Vector2 Position, float HalfExtent);

    private void InitializeFieldPvs()
    {
        SubscribeLocalEvent<TemporalAnomalyFieldComponent, ComponentShutdown>(OnFieldShutdown);
    }

    private void UpdateFieldPvs()
    {
        _fieldViewers.Clear();
        _desiredViewers.Clear();
        var enabled = _cfg.GetCVar(CVars.NetPVS);
        var collected = false;
        // Пауза карты останавливает радиус, но поле остаётся видимым для камер.
        var fields = AllEntityQuery<TemporalAnomalyFieldComponent, TimeDilationFieldComponent, TransformComponent>();
        while (fields.MoveNext(out var uid, out var temporal, out var field, out var transform))
        {
            if (!enabled || transform.MapID == MapId.Nullspace || field.Shader == null ||
                TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
            {
                ClearFieldViewers((uid, temporal));
                continue;
            }

            var radius = _timeDilation.GetFieldRadius((uid, field));
            if (!float.IsFinite(radius) || radius <= 0f)
            {
                ClearFieldViewers((uid, temporal));
                continue;
            }

            if (!collected)
            {
                CollectFieldViewers();
                collected = true;
            }

            var center = _transform.GetWorldPosition(transform);
            var padding = float.IsFinite(field.ShaderPadding) ? MathF.Max(1f, field.ShaderPadding) : 1f;
            var visualRadius = radius * padding;
            var radiusSquared = visualRadius * visualRadius;
            _desiredViewers.Clear();
            foreach (var viewer in _fieldViewers)
            {
                if (viewer.Map != transform.MapID)
                    continue;

                var gap = Vector2.Max(Vector2.Zero, Vector2.Abs(viewer.Position - center) - new Vector2(viewer.HalfExtent));
                if (gap.LengthSquared() <= radiusSquared)
                    _desiredViewers.Add(viewer.Session);
            }

            foreach (var previous in temporal.Viewers)
            {
                if (!_desiredViewers.Contains(previous))
                    _pvsOverrides.RemoveSessionOverride(uid, previous);
            }

            foreach (var next in _desiredViewers)
            {
                if (!temporal.Viewers.Contains(next))
                    _pvsOverrides.AddSessionOverride(uid, next);
            }

            temporal.Viewers.Clear();
            temporal.Viewers.UnionWith(_desiredViewers);
        }

        _fieldViewers.Clear();
        _desiredViewers.Clear();
    }

    private void CollectFieldViewers()
    {
        var viewSize = MathF.Max(_cfg.GetCVar(CVars.NetPvsPriorityRange), _cfg.GetCVar(CVars.NetMaxUpdateRange));
        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            if (session.AttachedEntity is { } attached)
                AddFieldViewer(session, attached, viewSize);

            foreach (var viewer in session.ViewSubscriptions)
            {
                if (viewer != session.AttachedEntity)
                    AddFieldViewer(session, viewer, viewSize);
            }
        }
    }

    private void AddFieldViewer(ICommonSession session, EntityUid uid, float viewSize)
    {
        if (!_pvsTransformQuery.TryComp(uid, out var transform) || transform.MapID == MapId.Nullspace)
            return;

        var position = _transform.GetWorldPosition(transform);
        var scale = 1f;
        if (_pvsEyeQuery.TryComp(uid, out var eye))
        {
            position += eye.Offset;
            scale = MathF.Max(eye.PvsScale, MathF.Max(eye.Zoom.X, eye.Zoom.Y));
        }

        if (_pvsContentEyeQuery.TryComp(uid, out var contentEye))
        {
            // Зум SS14 может меняться независимо от масштаба PVS и плавно догонять целевое значение.
            var zoom = Vector2.Max(contentEye.TargetZoom, contentEye.MaxZoom);
            scale = MathF.Max(scale, MathF.Max(zoom.X, zoom.Y));
        }

        // Запас покрывает перемещение камеры до доставки следующего состояния.
        var halfExtent = MathF.Max(1f, viewSize * scale) * 0.5f + 2f;
        _fieldViewers.Add(new FieldViewer(session, transform.MapID, position, halfExtent));
    }

    private void OnFieldShutdown(Entity<TemporalAnomalyFieldComponent> ent, ref ComponentShutdown args)
    {
        ClearFieldViewers(ent);
        CleanupRecallFieldShutdown(ent.Comp);
    }

    private void ClearFieldViewers(Entity<TemporalAnomalyFieldComponent> ent)
    {
        foreach (var viewer in ent.Comp.Viewers)
            _pvsOverrides.RemoveSessionOverride(ent.Owner, viewer);
        ent.Comp.Viewers.Clear();
    }
}
