using System.Numerics;
using Content.Shared.BarSign;
using Content.Shared.Power;
using Content.Shared.Temperature;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Sunrise.Options.UI;

public sealed partial class SettingsPreviewSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private PointLightSystem _pointLights = default!;

    // Срез Resources/Maps/_Sunrise/Station/bagel.yml, грид 2, X 9..28, Y -28..-34.
    // Буква обозначает покрытие, цифра — вариант тайла. Ряды идут с севера на юг.
    private static readonly string[] BarFloor =
    [
        "P0 H0 H0 H1 H2 H0 H3 G3 H1 H3 T1 T0 L2 P0 F0 F0 F0 F0 P0 M0",
        "P0 P0 P0 T1 T2 W0 H1 G3 H2 H2 T0 T1 L2 P0 F0 F0 F0 F0 P0 M2",
        "P0 H0 T2 T1 T1 W0 H2 H2 H1 H1 T0 T1 L0 P0 D2 P0 P0 P0 P0 M3",
        "P0 H1 T2 T0 T1 W2 H2 H2 H2 W0 W1 W1 H3 D0 D0 C1 C2 C1 D2 S3",
        "P0 H3 T1 T1 T1 W0 H3 G3 H1 G1 G1 G1 H1 D3 D1 D3 D1 D0 D3 S3",
        "P0 H0 T3 T0 T0 W3 H3 G2 H0 W1 W0 W2 H0 D1 C2 C1 C3 C1 D0 S2",
        "P0 P0 D1 P0 P0 H2 H0 H1 H1 G0 G1 G0 H3 D0 C2 C2 C1 C0 D0 S1",
    ];

    internal static readonly Vector2 BarCenter = new(19f, -30.5f);
    internal static readonly Vector2 GrillPosition = new(25.5f, -30.5f);

    private EntityUid CreateBagelBar(EntityUid grid, MapGridComponent component)
    {
        int TileId(char key) => key switch
        {
            'P' => _tiles["Plating"].TileId,
            'H' => _tiles["FloorDarkHerringbone"].TileId,
            'T' => _tiles["FloorWoodTile"].TileId,
            'W' => _tiles["FloorWood"].TileId,
            'L' => _tiles["FloorWoodLarge"].TileId,
            'G' => _tiles["FloorGlass"].TileId,
            'D' => _tiles["FloorDarkMono"].TileId,
            'C' => _tiles["FloorSteelCheckerDark"].TileId,
            'F' => _tiles["FloorFreezer"].TileId,
            'M' => _tiles["FloorDarkMini"].TileId,
            'S' => _tiles["FloorSteelHerringbone"].TileId,
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };

        for (var row = 0; row < BarFloor.Length; row++)
        {
            var cells = BarFloor[row].Split(' ');
            for (var col = 0; col < cells.Length; col++)
            {
                var cell = cells[col];
                var tile = new Tile(TileId(cell[0]), variant: (byte) (cell[1] - '0'));
                _maps.SetTile(grid, component, new Vector2i(9 + col, -28 - row), tile);
            }
        }

        EntityUid Place(string prototype, int x, int y, int degrees = 0)
        {
            var uid = Spawn(prototype, new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
            if (degrees != 0)
                _transform.SetLocalRotationNoLerp(uid, Angle.FromDegrees(degrees));
            return uid;
        }

        // Для клиентской сцены оставляем обстановку без кабелей, труб и серверных спавнеров.
        // Светильники работают без сети, состояние вывески и гриля задаём через Appearance.
        // Бар
        Place("WallReinforced", 9, -28, 90);
        Place("WallReinforced", 9, -29, 90);
        Place("WallReinforced", 9, -30, 90);
        var sign = Place("BarSignTheOuterSpess", 9, -31, 90);
        Place("WallReinforced", 9, -31, 90);
        Place("WallReinforced", 9, -32, 90);
        Place("WallReinforced", 9, -33);
        Place("WallReinforced", 9, -34);
        Place("Table", 10, -28);
        Place("WallReinforced", 10, -29, -90);
        _pointLights.SetColor(Place("AlwaysPoweredWallLight", 10, -30, 90), Color.FromHex("#9E00FF"));
        Place("VendingMachineBooze", 10, -30);
        Spawn("DrinkGlass", new EntityCoordinates(grid, 10.56f, -30.22f));
        Spawn("DrinkGlass", new EntityCoordinates(grid, 10.81f, -30.34f));
        Place("TableWood", 10, -31);
        Place("BoozeDispenser", 10, -32, 90);
        Place("TableWood", 10, -32);
        _pointLights.SetColor(Place("AlwaysPoweredWallLight", 10, -33, 90), Color.FromHex("#9E00FF"));
        Place("SodaDispenser", 10, -33, 90);
        Place("TableWood", 10, -33);
        Place("WallReinforced", 10, -34);
        Place("WallReinforced", 11, -29, 180);
        Place("AirlockBarLocked", 11, -34);
        Place("PottedPlantRose5", 12, -33);
        Place("SinkWide", 12, -33, 180);
        Place("PaintingNightHawks", 12, -34);
        Place("WallReinforced", 12, -34);
        Spawn("Ashtray", new EntityCoordinates(grid, 13.53f, -29.27f));
        Place("TableCounterWood", 13, -30);
        Place("TableCounterWood", 13, -31);
        Spawn("PlushieSlime", new EntityCoordinates(grid, 13.28f, -32f));
        Place("TableCounterWood", 13, -32);
        Spawn("PlushieLizard", new EntityCoordinates(grid, 13.56f, -32.37f));
        Place("TableCounterWood", 13, -33);
        Place("PosterLegitHighClassMartini", 13, -34, -90);
        Place("WallReinforced", 13, -34);
        Place("StoolBar", 14, -29, -90);
        Place("StoolBar", 14, -30, -90);
        Place("StoolBar", 14, -31, -90);
        Place("StoolBar", 14, -32, -90);
        Place("StoolBar", 14, -33, -90);
        Place("ATM", 14, -34, 90);
        Place("AlwaysPoweredWallLight", 14, -34, 90);

        // Столики и сцена
        Place("PottedPlant10", 18, -28);
        Place("Railing", 18, -28, 180);
        Place("PottedPlant21", 18, -29);
        Place("PottedPlantAlt6", 18, -30);
        Place("CarpetBlack", 18, -32, -90);
        Place("ChairWood", 18, -32, 90);
        Place("CarpetBlack", 18, -34, -90);
        Place("ChairWood", 18, -34, 90);
        Place("CarpetPink", 19, -28);
        Place("Railing", 19, -28, -90);
        Place("CarpetPink", 19, -29);
        Place("Railing", 19, -29, -90);
        Place("CarpetPink", 19, -30);
        Place("PottedPlant8", 19, -30);
        Place("RailingCorner", 19, -30, -90);
        Spawn("Ashtray", new EntityCoordinates(grid, 19.49f, -31.39f));
        Place("CarpetBlack", 19, -32, -90);
        Place("TableFancyBlack", 19, -32, 180);
        Place("CarpetBlack", 19, -34, -90);
        Place("TableFancyBlack", 19, -34, -90);
        Place("CarpetPink", 20, -28);
        Spawn("ChairWood", new EntityCoordinates(grid, 20.5f, -27.44f));
        Place("CarpetPink", 20, -29);
        Place("PianoInstrument", 20, -29);
        Place("CarpetPink", 20, -30);
        Place("PottedPlant24", 20, -30);
        Place("Railing", 20, -30);
        Place("CarpetBlack", 20, -32, -90);
        Place("ChairWood", 20, -32, -90);
        Place("CarpetBlack", 20, -34, -90);
        Place("ChairWood", 20, -34, -90);
        Place("CarpetPink", 21, -28);
        Place("TableWood", 21, -28, -90);
        Place("CarpetPink", 21, -29);
        Place("AlwaysPoweredlightPink", 21, -29, -90);
        Spawn("SaxophoneInstrument", new EntityCoordinates(grid, 21.4f, -28.33f));
        Place("TableWood", 21, -29);
        Place("CarpetPink", 21, -30);
        Place("Railing", 21, -30);

        // Раздача и кухня
        Place("WallSolid", 22, -28, -90);
        Place("WallSolid", 22, -29, 180);
        Place("NoticeBoard", 22, -30);
        Place("WallSolid", 22, -30, 180);
        Place("TableReinforced", 22, -31);
        Place("VendingMachineCondiments", 22, -31);
        Spawn("DeskBell", new EntityCoordinates(grid, 22.46f, -31.49f));
        Place("TableReinforced", 22, -32);
        Place("TableReinforced", 22, -33);
        Place("TableReinforced", 22, -34);
        Place("AirlockFreezerKitchenHydroLocked", 23, -30);
        Place("FoodCartCold", 24, -29, -90);
        Place("PosterContrabandEAT", 24, -30);
        Place("WallSolid", 24, -30);
        Place("Table", 24, -31, -90);
        Place("KitchenReagentGrinder", 24, -34);
        Place("Table", 24, -34);
        Place("WallSolid", 25, -30, 180);
        _appearance.SetData(Place("KitchenElectricGrill", 25, -31), EntityHeaterVisuals.Setting, EntityHeaterSetting.High);
        Place("AlwaysPoweredWallLight", 25, -31);
        Place("Table", 25, -31, -90);
        Place("Table", 25, -34);
        Place("LockerFreezer", 26, -28);
        Place("CrateFreezer", 26, -29);
        Place("WallSolid", 26, -30, 180);
        _appearance.SetData(Place("KitchenElectricGrill", 26, -31), EntityHeaterVisuals.Setting, EntityHeaterSetting.High);
        Place("Table", 26, -31, -90);
        Place("WallSolid", 27, -28, 180);
        Place("AirAlarmFreezer", 27, -29, -90);
        Place("WallSolid", 27, -29, 180);
        Place("SignNosmoking", 27, -30);
        Place("WallSolid", 27, -30, 180);
        Place("Table", 27, -31, -90);
        Place("Table", 27, -32, -90);
        Place("Table", 27, -33, -90);
        Place("Table", 27, -34, -90);
        Place("TableCounterMetal", 28, -28);
        Place("VendingMachineNutri", 28, -29);
        Place("AlwaysPoweredWallLight", 28, -30, 90);
        Place("VendingMachineSeeds", 28, -30);

        _appearance.SetData(sign, PowerDeviceVisuals.Powered, true);
        _appearance.SetData(sign, BarSignVisuals.BarSignPrototype, "TheOuterSpess");
        return sign;
    }
}
