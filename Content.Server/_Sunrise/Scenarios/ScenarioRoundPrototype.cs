using Content.Server._Sunrise.Presets;
using Content.Server.GameTicking.Presets;
using Content.Server.Maps;
using Content.Shared._Sunrise.Scenarios;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Scenarios;

/// <summary>
/// Серверные настройки раунда для <see cref="ScenarioPrototype"/> с тем же ID.
/// Для пустых полей действуют настройки сервера. У обычной станции такого прототипа нет.
/// </summary>
[Prototype]
public sealed partial class ScenarioRoundPrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Карты сценария. Если ни одна не подходит по числу игроков, раунд пройдёт на обычной станции.
    /// </summary>
    [DataField]
    public ProtoId<GameMapPoolPrototype>? MapPool;

    /// <summary>
    /// Режимы, из которых выбирают голосованием.
    /// </summary>
    [DataField]
    public ProtoId<GamePresetPoolPrototype>? PresetPool;

    /// <summary>
    /// Режим, который действует без голосования.
    /// </summary>
    [DataField]
    public ProtoId<GamePresetPrototype>? DefaultPreset;

    /// <summary>
    /// Режимы, которые сервер пробует по очереди, если выбранный не смог начаться.
    /// </summary>
    [DataField]
    public List<ProtoId<GamePresetPrototype>> FallbackPresets = new();

    /// <summary>
    /// Правила, которые добавляются к правилам любого режима.
    /// </summary>
    [DataField]
    public List<EntProtoId> Rules = new();

    /// <summary>
    /// С какого числа игроков сценарий попадает в голосование. Команда администратора это число не проверяет.
    /// </summary>
    [DataField]
    public int? MinPlayers;

    /// <summary>
    /// До какого числа игроков сценарий попадает в голосование. Команда администратора это число не проверяет.
    /// </summary>
    [DataField]
    public int? MaxPlayers;

    /// <summary>
    /// Предлагать ли в голосовании за режим Рассказчика.
    /// </summary>
    [DataField]
    public bool AllowStoryteller;
}
