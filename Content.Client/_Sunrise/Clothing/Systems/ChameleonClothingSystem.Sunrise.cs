using Content.Client.Holiday;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Holiday;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

// ReSharper disable once CheckNamespace
namespace Content.Client.Clothing.Systems;

public sealed partial class ChameleonClothingSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private IResourceCache _resCache = default!;
    [Dependency] private SpriteSystem _sprite = default!;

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

        if (proto.TryComp(out HolidayRsiSwapComponent? rsiSwap, Factory) &&
            rsiSwap.Sprite.TryGetValue(holidayKey, out var rsiString) &&
            TryComp<SpriteComponent>(uid, out var sprite))
        {
            var path = SpriteSpecifierSerializer.TextureRoot / rsiString;
            if (_resCache.TryGetResource(path, out RSIResource? rsi))
            {
                _sprite.SetBaseRsi((uid, sprite), rsi.RSI);
                _item.VisualsChanged(uid);
            }
        }

        if (proto.TryComp(out HolidayClothingSwapComponent? clothingSwap, Factory) &&
            clothingSwap.Sprite.TryGetValue(holidayKey, out var clothingRsiString))
        {
            _clothing.SetVisuals(uid, clothingRsiString);
        }
    }
}
