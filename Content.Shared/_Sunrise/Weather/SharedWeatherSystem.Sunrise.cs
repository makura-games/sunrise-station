using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Robust.Shared.Map.Components;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Shared.Weather;

public abstract partial class SharedWeatherSystem
{
    [Dependency] private EntityQuery<ImplicitRoofComponent> _implicitRoofQuery = default!;
    [Dependency] private EntityQuery<MapComponent> _mapQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    /// <summary>
    /// Укрывает ли от погоды сам пол. Данные крыши и стены на клетке проверяются отдельно.
    /// </summary>
    private bool IsSheltered(EntityUid grid, ContentTileDefinition tileDef)
    {
        // Настил, уложенный прямо на землю планеты, ещё не крыша
        if (_mapQuery.HasComp(grid))
            return false;

        if (!tileDef.Weather)
            return true;

        // Газон и грунт внутри корпуса, который стоит на планете, лежат под его крышей. Решётка остаётся открытой
        return !tileDef.MapAtmosphere
            && _implicitRoofQuery.HasComp(grid)
            && _gridQuery.HasComp(Transform(grid).MapUid);
    }
}
