namespace Content.Shared.Hands.EntitySystems;

public abstract partial class SharedHandsSystem
{
    /// Отвечает за локализованное форматирование списка удерживаемых предметов при осмотре персонажа.

    /// <summary>
    /// Форматирует список названий удерживаемых в руках предметов с учётом локализации.
    /// </summary>
    /// <param name="items">Список названий предметов в руках.</param>
    /// <returns>Отформатированная строка перечисления предметов.</returns>
    /// <summary>
    /// Форматирует список названий удерживаемых в руках предметов с учётом локализации.
    /// </summary>
    /// <param name="items">Список названий предметов в руках.</param>
    /// <returns>Отформатированная строка перечисления предметов.</returns>
    private string FormatHeldItemsList(List<string> items)
    {
        return items.Count switch
        {
            <= 0 => string.Empty,
            1 => items[0],
            2 => Loc.GetString("hands-examine-list-two", ("first", items[0]), ("second", items[1])),
            _ => Loc.GetString("hands-examine-list-many",
                ("items", string.Join(", ", items.GetRange(0, items.Count - 1))),
                ("last", items[^1]))
        };
    }
}
