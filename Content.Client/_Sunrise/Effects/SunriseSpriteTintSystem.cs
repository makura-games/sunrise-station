using Content.Client._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.Effects;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.Effects;

public sealed partial class SunriseSpriteTintSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<SunriseSpriteTintComponent> _tintQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    private readonly HashSet<EntityUid> _pendingSprites = new();

    public override void Initialize()
    {
        base.Initialize();
        EntityManager.ComponentAdded += OnComponentAdded;
        SubscribeLocalEvent<SunriseSpriteTintComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SunriseSpriteTintComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<SunriseSpriteTintComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SunriseSpriteTintComponent, AppearanceChangeEvent>(OnAppearance,
            after: [typeof(GenericVisualizerSystem), typeof(ClockworkMechVisualizerSystem)]);
    }

    public override void Shutdown()
    {
        EntityManager.ComponentAdded -= OnComponentAdded;
        _pendingSprites.Clear();
        base.Shutdown();
    }

    private void OnStartup(Entity<SunriseSpriteTintComponent> ent, ref ComponentStartup args) => Apply(ent);
    private void OnState(Entity<SunriseSpriteTintComponent> ent, ref AfterAutoHandleStateEvent args) => Apply(ent);
    private void OnAppearance(Entity<SunriseSpriteTintComponent> ent, ref AppearanceChangeEvent args) => Apply(ent);

    private void OnComponentAdded(AddedComponentEventArgs args)
    {
        // ComponentStartup спрайта занят SpriteTreeSystem, а MapInit не вызывается на сетевых сущностях клиента.
        if (args.BaseArgs.Component is SpriteComponent && _tintQuery.HasComp(args.BaseArgs.Owner))
            _pendingSprites.Add(args.BaseArgs.Owner);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        foreach (var uid in _pendingSprites)
        {
            if (!TerminatingOrDeleted(uid) && _tintQuery.TryComp(uid, out var tint))
                Apply((uid, tint));
        }
        _pendingSprites.Clear();
    }

    private void Apply(Entity<SunriseSpriteTintComponent> ent)
    {
        if (!_spriteQuery.TryComp(ent, out var sprite))
            return;
        ent.Comp.OriginalColor ??= sprite.Color;
        var color = ent.Comp.OriginalColor.Value * ent.Comp.Color;
        color.A = sprite.Color.A;
        _sprite.SetColor((ent.Owner, sprite), color);
    }

    private void OnShutdown(Entity<SunriseSpriteTintComponent> ent, ref ComponentShutdown args)
    {
        _pendingSprites.Remove(ent);
        if (!TerminatingOrDeleted(ent) && ent.Comp.OriginalColor is { } original && _spriteQuery.TryComp(ent, out var sprite))
        {
            original.A = sprite.Color.A;
            _sprite.SetColor((ent.Owner, sprite), original);
        }
    }
}
