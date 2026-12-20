using Robust.Shared.Utility;

namespace Content.Shared.DoAfter;

public sealed partial class DoAfterArgs
{
    /// <summary>
    /// Анимация для окружающих вместо шкалы. Шкала доступна исполнителю и наблюдающему за ним призраку.
    /// </summary>
    [DataField]
    public SpriteSpecifier.Rsi? ObserverAnimation;
}
