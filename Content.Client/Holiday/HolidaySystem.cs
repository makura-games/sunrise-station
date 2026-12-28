using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Holiday;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client.Holiday;

public sealed partial class HolidaySystem : EntitySystem
{
    [Dependency] private IResourceCache _rescache = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedItemSystem _item = default!; // Sunrise added - обновляем спрайт в руках при праздничной подмене RSI

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<HolidayRsiSwapComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<HolidayClothingSwapComponent, AppearanceChangeEvent>(OnAppearanceChange);
    }

    private void OnAppearanceChange(Entity<HolidayRsiSwapComponent> ent, ref AppearanceChangeEvent args)
    {
        if (!_appearance.TryGetData<string>(ent, HolidayVisuals.Holiday, out var data, args.Component))
            return;

        var comp = ent.Comp;
        if (!comp.Sprite.TryGetValue(data, out var rsistring) || args.Sprite == null)
            return;

        var path = SpriteSpecifierSerializer.TextureRoot / rsistring;
        if (_rescache.TryGetResource(path, out RSIResource? rsi))
        {
            _sprite.SetBaseRsi((ent.Owner, args.Sprite), rsi.RSI);
            _item.VisualsChanged(ent); // Sunrise added - обновляем inhand-спрайт, если предмет уже находится в руках
        }
    }

    // Sunrise-Start
    private void OnAppearanceChange(Entity<HolidayClothingSwapComponent> ent, ref AppearanceChangeEvent args)
    {
        if (!_appearance.TryGetData<string>(ent, HolidayVisuals.Holiday, out var data, args.Component))
            return;

        var comp = ent.Comp;
        if (!comp.Sprite.TryGetValue(data, out var rsistring) || args.Sprite == null)
            return;

        _clothing.SetVisuals(ent, rsistring);
    }
    // Sunrise-End
}
