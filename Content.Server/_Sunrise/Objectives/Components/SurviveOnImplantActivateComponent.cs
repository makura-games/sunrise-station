namespace Content.Server._Sunrise.Objectives.Components;

/// <summary>
/// Имплант с этим компонентом при ручной активации засчитывает владельцу цели «выжить».
/// </summary>
/// <remarks>
/// Нужен для имплантов, которые удаляют владельца (например, редспейс-имплант): после удаления тела разум
/// считается мёртвым, хотя персонаж не погиб, а покинул раунд. Срабатывание от смерти цель не засчитывает.
/// </remarks>
[RegisterComponent]
public sealed partial class SurviveOnImplantActivateComponent : Component;
