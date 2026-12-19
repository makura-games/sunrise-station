namespace Content.Server._Sunrise.Silicons.Borgs.Components;

/// <summary>
/// Маркер того, что гостевая роль на мозге создана именно системой ММИ.
/// Позволяет при извлечении мозга удалять только свою роль и не трогать
/// роли, созданные заранее администратором или другими системами.
/// </summary>
[RegisterComponent]
public sealed partial class MmiGhostRoleComponent : Component;
