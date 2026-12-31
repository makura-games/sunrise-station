using Robust.Shared.Prototypes;
// ReSharper disable once CheckNamespace
namespace Content.Shared.Roles;

/// <summary>
/// Расширение прототипа отдела для задания общих требований ко всем входящим в него должностям.
/// </summary>
public sealed partial class DepartmentPrototype
{
    /// <summary>
    /// Общие требования, применяемые ко всем должностям данного отдела.
    /// </summary>
    [DataField]
    public HashSet<JobRequirement>? Requirements;
}
