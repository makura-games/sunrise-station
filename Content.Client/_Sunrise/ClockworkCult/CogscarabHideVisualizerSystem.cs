using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Client.GameObjects;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Опускает укрывшегося скарабея под мебель и восстанавливает исходную глубину при раскрытии.
/// </summary>
public sealed partial class CogscarabHideVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    private readonly Dictionary<EntityUid, int> _originalDepth = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<CogscarabComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<CogscarabComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnState(Entity<CogscarabComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;
        if (ent.Comp.Hidden)
        {
            _originalDepth.TryAdd(ent, sprite.DrawDepth);
            _sprite.SetDrawDepth((ent, sprite), (int)DrawDepth.FloorObjects);
        }
        else
            Restore(ent);
    }

    private void OnShutdown(Entity<CogscarabComponent> ent, ref ComponentShutdown args) => Restore(ent);

    private void Restore(EntityUid uid)
    {
        if (_originalDepth.Remove(uid, out var depth) && !TerminatingOrDeleted(uid))
            _sprite.SetDrawDepth(uid, depth);
    }
}
