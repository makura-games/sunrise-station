namespace Content.Server._Sunrise.Parallax;

/// <summary>
/// Запоминает эффекты неба, запущенные от имени этой сущности: игрового правила или ядерной бомбы.
/// Когда источник завершается, по этому списку эффекты переводятся в угасание.
/// </summary>
[RegisterComponent, Access(typeof(SkyEffectSystem))]
public sealed partial class SkyEffectSourceComponent : Component
{
    /// <summary>
    /// Пары «карта — идентификатор записи эффекта».
    /// </summary>
    [ViewVariables]
    public List<(EntityUid Map, int Id)> Effects = [];
}
