using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Systems;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Клиентский визуализатор латунного окаменения (<see cref="ClockworkBrassPetrifiedComponent"/>):
/// окрашивает спрайт существа в золотисто-латунный оттенок.
/// </summary>
public sealed partial class ClockworkBrassPetrifiedVisualizerSystem : ClockworkBrassPetrifiedSystem
{
    [Dependency] private ClockworkSpriteColorSystem _colors = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, AfterAutoHandleStateEvent>(OnState);
    }

    protected override void OnStartup(Entity<ClockworkBrassPetrifiedComponent> ent, ref ComponentStartup args)
    {
        base.OnStartup(ent, ref args);
        ApplyTint(ent);
    }

    private void OnState(Entity<ClockworkBrassPetrifiedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        ApplyTint(ent);
    }

    protected override void OnShutdown(Entity<ClockworkBrassPetrifiedComponent> ent, ref ComponentShutdown args)
    {
        base.OnShutdown(ent, ref args);

        _colors.EndPetrified(ent.Owner);
    }

    private void ApplyTint(Entity<ClockworkBrassPetrifiedComponent> ent)
    {
        _colors.SetPetrified(ent.Owner, ent.Comp.TintColor);
    }
}
