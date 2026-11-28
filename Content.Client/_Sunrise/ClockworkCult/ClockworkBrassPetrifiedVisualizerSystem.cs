using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Systems;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Клиентский визуализатор латунного окаменения (<see cref="ClockworkBrassPetrifiedComponent"/>):
/// окрашивает спрайт существа в золотисто-латунный оттенок.
/// </summary>
public sealed partial class ClockworkBrassPetrifiedVisualizerSystem : ClockworkBrassPetrifiedSystem
{
    [Dependency] private SpriteSystem _sprite = default!;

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

        if (TerminatingOrDeleted(ent.Owner) || !ent.Comp.OriginalColorSaved || !TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        _sprite.SetColor((ent.Owner, sprite), ent.Comp.OriginalColor);
        ent.Comp.OriginalColorSaved = false;
    }

    private void ApplyTint(Entity<ClockworkBrassPetrifiedComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent.Owner, out var sprite))
            return;

        if (!ent.Comp.OriginalColorSaved)
        {
            ent.Comp.OriginalColor = sprite.Color;
            ent.Comp.OriginalColorSaved = true;
        }

        _sprite.SetColor((ent.Owner, sprite), ent.Comp.TintColor);
    }
}
