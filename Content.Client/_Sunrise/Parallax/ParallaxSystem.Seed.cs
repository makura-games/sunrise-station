using Content.Shared.Parallax;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-системой.
namespace Content.Client.Parallax;

/// <summary>
/// Часть системы параллакса, которая отдаёт seed неба текущего раунда.
/// </summary>
public sealed partial class ParallaxSystem
{
    /// <summary>
    /// Seed неба карты на раунд. Ноль — небо без случайных вариаций.
    /// </summary>
    public int GetParallaxSeed(EntityUid mapUid)
    {
        return TryComp<ParallaxComponent>(mapUid, out var parallax) ? parallax.Seed : 0;
    }
}
