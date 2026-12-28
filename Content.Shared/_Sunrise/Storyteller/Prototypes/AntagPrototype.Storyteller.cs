// ReSharper disable once CheckNamespace
namespace Content.Shared.Roles;

public sealed partial class AntagPrototype
{
    /// <summary>
    /// Тип присутствия антагониста: скрытный, громкий или динамически раскрывающийся.
    /// </summary>
    [DataField]
    public AntagPresenceType StorytellerPresence = AntagPresenceType.Silent;
}

/// <summary>
/// Определяет, как антагонист влияет на стресс экипажа в метриках станции.
/// </summary>
public enum AntagPresenceType : byte
{
    /// <summary>
    /// Скрытый антагонист: не повышает стресс самим фактом существования.
    /// </summary>
    Silent = 0,

    /// <summary>
    /// Открытый боевой антагонист: сразу даёт вклад в стресс экипажа.
    /// </summary>
    Loud = 1,

    /// <summary>
    /// Антагонист, который стартует скрытно, но становится громким при раскрытии режима.
    /// </summary>
    Dynamic = 2,
}
