#pragma warning disable IDE0130 // Пространство имён vanilla-контрола сохраняется для partial-расширения.
using Robust.Shared.Map;

namespace Content.Client.Shuttles.UI;

public partial class BaseShuttleControl
{
    // Sunrise added start - описания тайлов нужны для отрисовки их многоугольников на карте шаттлов
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    // Sunrise added end
}
