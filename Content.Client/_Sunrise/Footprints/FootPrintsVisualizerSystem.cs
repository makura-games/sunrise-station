using System.Linq;
using Content.Shared._Sunrise.Footprints;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.Footprints;

/// <summary>
/// Рисует каждый отпечаток тайла отдельным слоем одного спрайта.
/// </summary>
public sealed partial class FootprintVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    private static readonly string[] LayerKeys =
        Enumerable.Range(0, FootprintComponent.MaxMarks).Select(i => $"sunriseFootprint{i}").ToArray();

    [SubscribeLocalEvent]
    private void OnHandleState(Entity<FootprintComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!_spriteQuery.TryComp(ent, out var spriteComp))
            return;

        Entity<SpriteComponent?> sprite = (ent, spriteComp);
        var marks = ent.Comp.Marks;

        for (var i = 0; i < LayerKeys.Length; i++)
        {
            if (i >= marks.Count)
            {
                _sprite.RemoveLayer(sprite, LayerKeys[i], logMissing: false);
                continue;
            }

            var mark = marks[i];
            var layer = _sprite.LayerMapReserve(sprite, LayerKeys[i]);
            _sprite.LayerSetRsi(sprite, layer, ent.Comp.SpritePath, mark.State);
            _sprite.LayerSetOffset(sprite, layer, mark.Offset);
            _sprite.LayerSetRotation(sprite, layer, mark.Rotation);
            _sprite.LayerSetColor(sprite, layer, mark.Color);
        }
    }
}
