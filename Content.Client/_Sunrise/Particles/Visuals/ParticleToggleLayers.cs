using Content.Client.Toggleable;
using Content.Shared.Hands.Components;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Находит на спрайте владельца слои, которые включённый предмет рисует в руке.
/// </summary>
internal static class ParticleToggleLayers
{
    // Слои без своего ключа получают сгенерированный ключ с этим фрагментом.
    private const string GeneratedLayerMarker = "-toggle";

    /// <summary>
    /// Относится ли слой в руке к включённому состоянию предмета.
    /// </summary>
    public static bool IsToggleLayer(ToggleableVisualsComponent? visuals, string key)
    {
        if (key.Contains(GeneratedLayerMarker, StringComparison.Ordinal))
            return true;

        return visuals != null && HasMappedLayer(visuals.InhandVisuals, key);
    }

    /// <summary>
    /// Собирает ключи слоёв включённого состояния из слоёв, показанных в руке.
    /// </summary>
    public static void CollectToggleLayers(
        ToggleableVisualsComponent? visuals,
        HashSet<string> revealedLayers,
        List<string> result)
    {
        result.Clear();
        foreach (var key in revealedLayers)
        {
            if (IsToggleLayer(visuals, key))
                result.Add(key);
        }
    }

    private static bool HasMappedLayer(Dictionary<HandLocation, List<PrototypeLayerData>> inhandVisuals, string key)
    {
        foreach (var layers in inhandVisuals.Values)
        {
            foreach (var layer in layers)
            {
                if (layer.MapKeys?.Contains(key) == true)
                    return true;
            }
        }

        return false;
    }
}
