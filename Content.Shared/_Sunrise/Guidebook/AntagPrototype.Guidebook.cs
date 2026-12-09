namespace Content.Shared.Roles;

public sealed partial class AntagPrototype
{
    /// <summary>
    /// Автоматически открывать страницы из <see cref="Guides"/> при получении роли или нового тела.
    /// </summary>
    [DataField]
    public bool OpenGuidebookOnRoleAcquisition = true;
}
