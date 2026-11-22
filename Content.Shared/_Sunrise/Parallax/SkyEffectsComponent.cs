using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Parallax;

/// <summary>
/// Хранит эффекты неба, активные на карте. Вешается на сущность карты сервером
/// и синхронизируется с клиентами, которые по нему подмешивают слои и тонировку.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), UnsavedComponent]
[Access(typeof(SharedSkyEffectSystem))]
public sealed partial class SkyEffectsComponent : Component
{
    /// <summary>
    /// Активные и угасающие эффекты. Записи неизменяемы и заменяются целиком.
    /// </summary>
    [AutoNetworkedField, ViewVariables]
    public List<SkyEffectEntry> Effects = [];

    /// <summary>
    /// Следующий идентификатор записи. Используется только сервером.
    /// </summary>
    [ViewVariables]
    public int NextId;
}

/// <summary>
/// Один запущенный эффект неба.
/// </summary>
/// <param name="Id">Идентификатор записи, уникальный в пределах карты.</param>
/// <param name="Effect">Прототип эффекта.</param>
/// <param name="Start">Время запуска по серверным часам.</param>
/// <param name="End">Время завершения. <see langword="null"/> — эффект активен до явной остановки.</param>
[Serializable, NetSerializable]
public readonly record struct SkyEffectEntry(
    int Id,
    ProtoId<SkyEffectPrototype> Effect,
    TimeSpan Start,
    TimeSpan? End);
