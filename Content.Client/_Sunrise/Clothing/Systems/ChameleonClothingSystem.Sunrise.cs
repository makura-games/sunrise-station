using Content.Client.Holiday;
using Content.Shared.Clothing.Components;
using Content.Shared.Holiday;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Client.Clothing.Systems;

public sealed partial class ChameleonClothingSystem
{
    // Клиентское применение праздничной подмены RSI и одежды поверх выбранного прототипа хамелеона.
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private HolidaySystem _holiday = default!;

    private void InitializeSunriseHoliday()
    {
        SubscribeLocalEvent<ChameleonClothingComponent, AppearanceChangeEvent>(OnHolidayAppearanceChange);
    }

    private void OnHolidayAppearanceChange(Entity<ChameleonClothingComponent> ent, ref AppearanceChangeEvent args)
    {
        ApplyHolidayVisuals(ent.Owner, ent.Comp, args.Component);
    }

    /// <summary>
    /// Применяет праздничную подмену спрайта и одежды целевого прототипа к хамелеону,
    /// если на сущности активен соответствующий ключ HolidayVisuals.
    /// </summary>
    private void ApplyHolidayVisuals(EntityUid uid, ChameleonClothingComponent component, AppearanceComponent? appearance = null)
    {
        if (string.IsNullOrEmpty(component.Default) ||
            !ProtoMan.Resolve(component.Default, out EntityPrototype? proto))
            return;

        if (!Resolve(uid, ref appearance, false) ||
            !_appearance.TryGetData<string>(uid, HolidayVisuals.Holiday, out var holidayKey, appearance))
            return;

        if (proto.TryComp(out HolidayRsiSwapComponent? rsiSwap, Factory))
            _holiday.ApplyHolidayRsi(uid, rsiSwap, holidayKey);

        if (proto.TryComp(out HolidayClothingSwapComponent? clothingSwap, Factory))
            _holiday.ApplyHolidayClothing(uid, clothingSwap, holidayKey);
    }
}
