#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым vanilla-компонентом.
namespace Content.Shared.Parallax;

public sealed partial class ParallaxComponent
{
    /// <summary>
    /// Seed неба на текущий раунд. Ноль — небо без случайных вариаций.
    /// Задаётся сервером при инициализации карты и не сохраняется в файл карты.
    /// </summary>
    [AutoNetworkedField, ViewVariables(VVAccess.ReadWrite)]
    public int Seed;
}
