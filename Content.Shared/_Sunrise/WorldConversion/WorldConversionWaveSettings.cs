using Content.Shared._Sunrise.Effects;
using Content.Shared.EntityEffects;
using Robust.Shared.Audio;
using Content.Shared.Whitelist;

namespace Content.Shared._Sunrise.WorldConversion;

/// <summary>Границы, длительность и эффекты волны конверсии мира.</summary>
[DataDefinition]
public sealed partial class WorldConversionWaveSettings
{
    /// <summary>null охватывает все выбранные гриды; число ограничивает точный радиус в мировых координатах.</summary>
    [DataField]
    public float? Radius;

    [DataField]
    public float Duration = 19;

    /// <summary>Разрешает отменить текущую волну; иначе занятая система отклоняет новый запрос.</summary>
    [DataField]
    public bool ReplaceActive;

    /// <summary>Выбирает только гриды станции; если станций нет, используются все гриды карты.</summary>
    [DataField]
    public bool StationOnly;

    /// <summary>Разрешает дополнительные эффекты подписчиков фронта.</summary>
    [DataField]
    public bool ApplyEntityEffects;

    /// <summary>Штатные эффекты достигнутых сущностей; условия и фильтры задаются в самих EntityEffect.</summary>
    [DataField]
    public EntityEffect[] Effects = [];

    /// <summary>Отбирает цели дорогих эффектов до их применения и списания бюджета.</summary>
    [DataField] public EntityWhitelist? EffectsWhitelist;
    [DataField] public EntityWhitelist? EffectsBlacklist;

    /// <summary>Дешёвые эффекты окружения; разрешены также для источников света внутри контейнеров.</summary>
    [DataField] public EntityEffect[] EnvironmentEffects = [];

    /// <summary>Дешёвые эффекты объектов без аналога в карте замен.</summary>
    [DataField] public EntityEffect[] NoAnalogueEffects = [];

    /// <summary>Однократные эффекты запуска для игроков на карте волны.</summary>
    [DataField] public EntityEffect[] StartPlayerEffects = [];

    /// <summary>Эффекты игрока при первом пересечении фронта.</summary>
    [DataField] public EntityEffect[] PlayerEffects = [];

    /// <summary>Эффекты новой сущности после переноса разума.</summary>
    [DataField] public EntityEffect[] MindTransferredEffects = [];

    /// <summary>Звук запуска для игроков на карте волны.</summary>
    [DataField] public SoundSpecifier? StartSound;

    /// <summary>null оставляет оформление подписчику события начала волны.</summary>
    [DataField]
    public SunriseWaveVisualProfile? Visual;
}
