using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Planets;

/// <summary>
/// Точка интереса на планете: гнездо, рудная жила, лагерь, руины. Расставляет их <see cref="PlanetPoiSystem"/>.
/// </summary>
[Prototype]
public sealed partial class PlanetPoiPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Что стоит в точке.
    /// </summary>
    [DataField(required: true)]
    public PlanetPoiSource Source = default!;

    /// <summary>
    /// Радиус площадки в тайлах. На ней нет скал, лавы и растительности.
    /// </summary>
    [DataField]
    public int Radius = 3;

    /// <summary>
    /// Промежуток между краями площадок. Для пары точек берётся большее из двух значений.
    /// </summary>
    [DataField]
    public float Spacing = 20f;

    /// <summary>
    /// Наименьшее расстояние в тайлах от корпуса станции до центра точки.
    /// </summary>
    [DataField]
    public float MinDistance = 30f;

    /// <summary>
    /// Наибольшее расстояние в тайлах от корпуса станции до центра точки.
    /// </summary>
    [DataField]
    public float MaxDistance = 180f;

    /// <summary>
    /// Можно ли убрать с площадки скалы и лаву. Если нет, точка ищет место, где их нет и так.
    /// </summary>
    [DataField]
    public bool Clear = true;
}
