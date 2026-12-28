using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.VentCraw.Components;

/// <summary>Доступные порты трубы. Каждые четыре бита соответствуют направлениям одного слоя.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VentCrawTubeComponent : Component
{
    /// <summary>Порты, допустимые для ползания с учётом ориентации устройства.</summary>
    [AutoNetworkedField]
    public ushort Ports;

    /// <summary>Порты с проходимым соседом. Ссылки на сущности за пределами видимости не передаются.</summary>
    [AutoNetworkedField]
    public ushort Links;

    /// <summary>В коллекторе можно перейти на другой слой через противоположный порт.</summary>
    [AutoNetworkedField]
    public bool Manifold;
}
