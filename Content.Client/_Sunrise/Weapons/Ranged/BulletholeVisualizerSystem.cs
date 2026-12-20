using System.Numerics;
using Content.Shared._Sunrise.Weapons.Ranged;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;
using static Content.Shared._Sunrise.Weapons.Ranged.BulletholeComponent;

namespace Content.Client._Sunrise.Weapons.Ranged;

public sealed partial class BulletholeVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const int HoleSize = 3;
    private const int CellSize = EyeManager.PixelsPerMeter / GridSize;
    private const int CellPadding = CellSize - HoleSize;
    private const int JitterSteps = CellPadding + 1;
    private const float JitterRadius = CellPadding / 2f;
    private const int JitterSeed = 0;
    private static readonly (string Key, Vector2 Offset)[] Cells = CreateCells();

    private Texture? _texture;

    [SubscribeLocalEvent]
    private void OnAppearanceChange(Entity<BulletholeComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        args.TryGetData<ulong>(BulletholeVisuals.OccupiedCells, out var occupied);
        var changed = occupied ^ ent.Comp.RenderedCells;
        while (changed != 0)
        {
            var index = BitOperations.TrailingZeroCount(changed);
            changed &= changed - 1;
            if (index >= Cells.Length)
                break;

            var (key, offset) = Cells[index];
            if ((occupied & (1UL << index)) == 0)
            {
                _sprite.RemoveLayer((ent.Owner, sprite), key, logMissing: false);
                continue;
            }

            var layer = _sprite.LayerMapReserve((ent.Owner, sprite), key);
            _sprite.LayerSetTexture((ent.Owner, sprite), layer, _texture ??= GetHoleTexture());
            _sprite.LayerSetOffset((ent.Owner, sprite), layer, offset);
        }

        ent.Comp.RenderedCells = occupied;
    }

    private AtlasTexture GetHoleTexture()
    {
        var hole = new SpriteSpecifier.Rsi(new ResPath("_Sunrise/Effects/bulletholes.rsi"), "bullethole");
        var frame = (AtlasTexture)_sprite.Frame0(hole);
        var origin = frame.SubRegion.BottomLeft - new Vector2(0, HoleSize);
        return new AtlasTexture(frame.SourceTexture, UIBox2.FromDimensions(origin, new Vector2(HoleSize)));
    }

    private static (string Key, Vector2 Offset)[] CreateCells()
    {
        // Смещение внутри ячейки скрывает ровные ряды. Все клиенты получают одинаковые координаты.
        var random = new Random(JitterSeed);
        var cells = new (string, Vector2)[GridCellCount];
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = new Vector2(i % GridSize, i / GridSize);
            var jitter = new Vector2(random.Next(JitterSteps), random.Next(JitterSteps)) - new Vector2(JitterRadius);
            var pixels = (cell - new Vector2(GridCenter)) * CellSize + jitter;
            cells[i] = ($"sunriseBullethole{i}", pixels / EyeManager.PixelsPerMeter);
        }

        return cells;
    }
}
