using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared.Roles;

/// <summary>
/// Расширение ролевой системы для объединения требований должности и отделов, к которым она относится.
/// </summary>
public abstract partial class SharedRoleSystem
{
    [Dependency] private IPrototypeManager _protoSunrise = default!;

    /// <summary>
    /// Объединяет базовые требования должности с требованиями всех отделов, содержащих эту должность.
    /// </summary>
    /// <returns>Возвращает объединённый набор требований или исходный набор, если у отделов нет ограничений.</returns>
    public HashSet<JobRequirement>? AppendDepartmentRequirements(
        JobPrototype job,
        HashSet<JobRequirement>? baseRequirements)
    {
        HashSet<JobRequirement>? combined = null;

        foreach (var dept in _protoSunrise.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (dept.Requirements is not { Count: > 0 } || !dept.Roles.Contains(job.ID))
                continue;

            combined ??= baseRequirements != null
                ? new HashSet<JobRequirement>(baseRequirements)
                : new HashSet<JobRequirement>();

            foreach (var req in dept.Requirements)
            {
                if (req is TraitsRequirement traitsReq &&
                    combined.OfType<TraitsRequirement>().Any(existing =>
                        existing.Inverted == traitsReq.Inverted &&
                        existing.Traits.SetEquals(traitsReq.Traits)))
                {
                    continue;
                }

                combined.Add(req);
            }
        }

        return combined ?? baseRequirements;
    }
}
