using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Hands;

/// <summary>
/// Предмет-заклинание, действующий только в руке и исчезающий при извлечении.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class HandSpellComponent : Component
{
    /// <summary>
    /// Разрешает техническое перекладывание между руками без смены родителя-владельца.
    /// </summary>
    [DataField]
    public bool PreserveOnReequip;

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
