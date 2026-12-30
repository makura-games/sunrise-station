using Content.Server.Holiday;
using Content.Shared.Holiday;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Clothing.Systems;

public sealed partial class ChameleonClothingSystem
{
    // Серверная синхронизация ключа HolidayVisuals в AppearanceComponent хамелеона при смене прототипа.
    [Dependency] private HolidaySystem _holiday = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    /// <summary>
    /// Устанавливает или сбрасывает праздничный ключ в AppearanceComponent хамелеона
    /// в зависимости от HolidayVisuals целевого прототипа и текущих праздников.
    /// </summary>
    private void UpdateHolidayVisuals(EntityUid uid, EntityPrototype proto)
    {
        if (proto.TryComp(out HolidayVisualsComponent? holidayVisuals, Factory))
        {
            foreach (var (key, holidays) in holidayVisuals.Holidays)
            {
                if (!HasActiveHoliday(holidays))
                    continue;

                var appearance = EnsureComp<AppearanceComponent>(uid);
                _appearance.SetData(uid, HolidayVisuals.Holiday, key, appearance);
                return;
            }
        }

        if (TryComp<AppearanceComponent>(uid, out var existing))
            _appearance.RemoveData(uid, HolidayVisuals.Holiday, existing);
    }

    private bool HasActiveHoliday(List<ProtoId<HolidayPrototype>> holidays)
    {
        foreach (var holiday in holidays)
        {
            if (_holiday.IsCurrentlyHoliday(holiday))
                return true;
        }

        return false;
    }
}
