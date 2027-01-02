using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

// ReSharper disable once CheckNamespace
namespace Content.Client.Holiday;

public sealed partial class HolidaySystem
{
    // Публичные методы применения праздничных RSI для переиспользования в других клиентских системах (например, хамелеоне).
    [Dependency] private SharedItemSystem _item = default!;

    /// <summary>
    /// Применяет праздничную подмену базового RSI спрайта и обновляет визуалы предмета в руках.
    /// </summary>
    public void ApplyHolidayRsi(Entity<SpriteComponent?> ent, HolidayRsiSwapComponent rsiSwap, string holidayKey)
    {
        if (!rsiSwap.Sprite.TryGetValue(holidayKey, out var rsiString) ||
            !Resolve(ent, ref ent.Comp, false))
            return;

        var path = SpriteSpecifierSerializer.TextureRoot / rsiString;
        if (!_rescache.TryGetResource(path, out RSIResource? rsi))
            return;

        _sprite.SetBaseRsi((ent.Owner, ent.Comp), rsi.RSI);
        _item.VisualsChanged(ent);
    }

    /// <summary>
    /// Применяет праздничную подмену RSI экипированной одежды.
    /// </summary>
    public void ApplyHolidayClothing(EntityUid uid, HolidayClothingSwapComponent clothingSwap, string holidayKey)
    {
        if (!clothingSwap.Sprite.TryGetValue(holidayKey, out var rsiString))
            return;

        _clothing.SetVisuals(uid, rsiString);
    }
}
