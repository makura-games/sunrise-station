using Content.Shared.Foldable;

namespace Content.Shared._Sunrise.Foldable;

public sealed partial class FoldableLightSystem : EntitySystem
{
    [Dependency] private SharedPointLightSystem _light = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FoldableLightComponent, FoldedEvent>(OnFolded);
    }

    private void OnFolded(Entity<FoldableLightComponent> ent, ref FoldedEvent args)
    {
        if (_light.TryGetLight(ent, out var light))
            _light.SetEnabled(ent, !args.IsFolded, light);
    }
}
