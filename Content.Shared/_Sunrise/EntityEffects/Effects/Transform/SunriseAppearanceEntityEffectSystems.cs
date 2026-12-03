using Content.Shared._Sunrise.Effects;
using Content.Shared.EntityEffects;
using Content.Shared.Light.Components;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Задаёт сохраняемый оттенок спрайта; содержимое контейнеров не получает сетевых компонентов.</summary>
public sealed partial class SunriseSpriteTint : EntityEffectBase<SunriseSpriteTint>
{
    [DataField(required: true)] public Color Color;
}

public sealed partial class SunriseSpriteTintEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseSpriteTint>
{
    [Dependency] private SharedContainerSystem _containers = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseSpriteTint> args)
    {
        if (_containers.IsEntityOrParentInContainer(entity))
            return;
        var tint = EnsureComp<SunriseSpriteTintComponent>(entity);
        if (tint.Color == args.Effect.Color)
            return;
        tint.Color = args.Effect.Color;
        Dirty(entity, tint);
    }
}

/// <summary>Меняет цвет существующего источника света и сохраняет его после переключений питания.</summary>
public sealed partial class SunriseLightColor : EntityEffectBase<SunriseLightColor>
{
    [DataField(required: true)] public Color Color;
}

public sealed partial class SunriseLightColorEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseLightColor>
{
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseLightColor> args)
    {
        if (!_lights.TryGetLight(entity, out var light))
            return;
        var color = EnsureComp<SunriseLightColorComponent>(entity);
        if (color.Color != args.Effect.Color)
        {
            color.Color = args.Effect.Color;
            Dirty(entity, color);
        }
        if (light.Color != color.Color)
            _lights.SetColor(entity, color.Color, light);
        if (TryComp<AppearanceComponent>(entity, out var appearance) &&
            _appearance.TryGetData<Color>(entity, EmergencyLightVisuals.Color, out _, appearance))
            _appearance.SetData(entity, EmergencyLightVisuals.Color, color.Color, appearance);
    }
}

/// <summary>Добавляет заданные компоненты, сохраняя уже существующие экземпляры.</summary>
public sealed partial class SunriseAddComponents : EntityEffectBase<SunriseAddComponents>
{
    [DataField(required: true)] public ComponentRegistry Components = new();
}

public sealed partial class SunriseAddComponentsEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseAddComponents>
{
    [Dependency] private INetManager _net = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseAddComponents> args)
    {
        if (_net.IsClient)
            return;

        EntityManager.AddComponents(entity, args.Effect.Components, false);
    }
}
