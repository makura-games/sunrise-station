using Content.Shared._Sunrise.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Popups;

/// <summary>
/// Отправляет группы числовых плашек только выбранным вызывающей системой получателям.
/// </summary>
public sealed partial class SunriseFloatingPopupSystem : EntitySystem
{
    [Dependency] private SunriseFloatingPopupStyleSystem _styles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    /// <summary>
    /// Отправляет ненулевые строки одной группой. Не расширяет фильтр и не записывает приватные данные в серверный реплей.
    /// </summary>
    public void Show(EntityUid source, SunriseFloatingPopupEntry[] entries, Filter recipients)
    {
        if (entries.Length == 0 || Deleted(source))
            return;

        MapCoordinates? fallbackPosition = null;
        if (_xformQuery.TryGetComponent(source, out var xform) && xform.MapID != MapId.Nullspace)
            fallbackPosition = _transform.GetMapCoordinates(source, xform);

        Show(GetNetEntity(source), entries, recipients, fallbackPosition);
    }

    // За время накопления урона цель может быть уничтожена.
    internal void Show(NetEntity source, SunriseFloatingPopupEntry[] entries, Filter recipients,
        MapCoordinates? fallbackPosition, uint? damageStartTick = null)
    {
        var rows = new List<SunriseFloatingPopupEntry>(entries.Length);
        foreach (var entry in entries)
        {
            if (entry.Amount == 0)
                continue;

            rows.Add(entry with { Style = _styles.ResolveStyle(entry.Style).ID });
        }

        if (rows.Count == 0)
            return;

        // Собственный массив нужен также для очереди реплея: вызывающий код может переиспользовать исходные строки.
        var message = new SunriseFloatingPopupEvent(source, rows.ToArray(), fallbackPosition, damageStartTick);
        RaiseNetworkEvent(message, recipients, recordReplay: false);
    }
}
