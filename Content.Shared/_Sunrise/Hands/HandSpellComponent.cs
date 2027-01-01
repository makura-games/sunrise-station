using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Hands;

/// <summary>
/// Предмет-заклинание, действующий только в руке и исчезающий при извлечении.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class HandSpellComponent : Component
{
    /// <summary>
    /// Разрешает системе заклинаний перекладывать предмет между руками владельца.
    /// </summary>
    [DataField]
    public bool PreserveOnReequip;

    /// <summary>Действует только на время синхронного переноса в другую руку.</summary>
    public bool Reequipping;

    /// <summary>
    /// Владелец, впервые взявший заклинание.
    /// </summary>
    [AutoNetworkedField]
    public EntityUid? InitialHolder;

    /// <summary>
    /// Исходная рука; переключение активной руки её не меняет.
    /// </summary>
    [AutoNetworkedField]
    public string? InitialHand;

    /// <summary>
    /// Заклинание уже недействительно, даже если его отложенное удаление ещё не завершено.
    /// </summary>
    [AutoNetworkedField]
    public bool Dispelled;
}

/// <summary>
/// Заклинание развеяно; культовая система может вернуть оставшиеся заряды.
/// </summary>
[ByRefEvent]
public readonly record struct HandSpellDispelledEvent(EntityUid? Holder);
