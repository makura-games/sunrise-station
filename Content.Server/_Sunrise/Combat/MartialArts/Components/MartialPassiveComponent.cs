namespace Content.Server._Sunrise.Combat.MartialArts.Components;

/// <summary>Только носители зависимостей без надёжного события или реакций на движение.</summary>
[RegisterComponent]
public sealed partial class MartialPassiveComponent : Component
{
    /// <summary>Предыдущее измерение для переходов. Отсутствует, если движение не отслеживается.</summary>
    public bool? Moving;
}
