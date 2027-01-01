using System.Linq;
using System.Numerics;
using Content.Shared._Sunrise.Weapons.Ranged;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using static Content.Shared._Sunrise.Weapons.Ranged.BulletholeComponent;

namespace Content.Client._Sunrise.Weapons.Ranged;

public sealed partial class BulletholeVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    private const int CellSize = EyeManager.PixelsPerMeter / GridSize;
    private static readonly string[] LayerKeys =
        Enumerable.Range(0, GridCellCount).Select(i => $"sunriseBullethole{i}").ToArray();

    [SubscribeLocalEvent]
    private void OnAppearanceChange(Entity<BulletholeComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        args.TryGetData<BulletholeVisualsData>(BulletholeVisuals.Holes, out var holes);
        var rendered = ent.Comp.Rendered;
        if (ReferenceEquals(holes, rendered))
            return;

        ent.Comp.Rendered = holes;
        if (rendered != null)
        {
            foreach (var impact in rendered.Impacts)
            {
                if (holes == null || !holes.Impacts.Contains(impact))
                    _sprite.RemoveLayer((ent.Owner, sprite), LayerKeys[impact.Cell], logMissing: false);
            }
        }

        if (holes == null)
            return;

        foreach (var impact in holes.Impacts)
        {
            if (rendered == null || !rendered.Impacts.Contains(impact))
                AddLayer((ent.Owner, sprite), impact);
        }
    }

    private void AddLayer(Entity<SpriteComponent?> wall, BulletholeImpact impact)
    {
        if (!_prototype.TryIndex(impact.Mark, out var mark) || mark.Sprites.Count == 0)
            return;

        // Рисунок и сдвиг зависят только от стены и ячейки, поэтому одинаковы у всех клиентов.
        var hash = GetHash(GetNetEntity(wall).Id, impact.Cell);
        var jitter = new Vector2(hash & 1, (hash >> 1) & 1);
        var cell = new Vector2(impact.Cell % GridSize, impact.Cell / GridSize);
        var pixels = (cell - new Vector2(GridCenter)) * CellSize + jitter;

        var layer = _sprite.LayerMapReserve(wall, LayerKeys[impact.Cell]);
        _sprite.LayerSetSprite(wall, layer, mark.Sprites[(int) ((hash >> 2) % (uint) mark.Sprites.Count)]);
        _sprite.LayerSetOffset(wall, layer, pixels / EyeManager.PixelsPerMeter);
    }

    private static uint GetHash(int wall, int cell)
    {
        // У соседних стен и ячеек близкие номера. Перемешиваем биты, чтобы рисунки не складывались в узор.
        var hash = (uint)(wall * GridCellCount + cell);
        hash = (hash ^ (hash >> 16)) * 0x45d9f3b;
        hash = (hash ^ (hash >> 16)) * 0x45d9f3b;
        return hash ^ (hash >> 16);
    }
}
