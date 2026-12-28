using Content.Server.Holiday;
using Content.Shared.Holiday;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Clothing.Systems;

public sealed partial class ChameleonClothingSystem
{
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
                if (!holidays.Exists(h => _holiday.IsCurrentlyHoliday(h)))
                    continue;

                var appearance = EnsureComp<AppearanceComponent>(uid);
                _appearance.SetData(uid, HolidayVisuals.Holiday, key, appearance);
                return;
            }
        }

        if (TryComp<AppearanceComponent>(uid, out var existing))
            _appearance.RemoveData(uid, HolidayVisuals.Holiday, existing);
    }
}
