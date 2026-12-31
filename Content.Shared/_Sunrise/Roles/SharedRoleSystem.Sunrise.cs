using System.Linq;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Roles;

/// <summary>
/// Расширение ролевой системы для объединения требований должности и отделов, к которым она относится.
/// </summary>
public abstract partial class SharedRoleSystem
{
    /// <summary>
    /// Объединяет базовые требования должности с требованиями всех отделов, содержащих эту должность.
    /// </summary>
    /// <returns>Возвращает объединённый набор требований или исходный набор, если у отделов нет ограничений.</returns>
    public HashSet<JobRequirement>? AppendDepartmentRequirements(
        JobPrototype job,
        HashSet<JobRequirement>? baseRequirements)
    {
        if (!job.SetPreference)
            return baseRequirements;

        HashSet<JobRequirement>? combined = null;

        foreach (var dept in ProtoMan.EnumeratePrototypes<DepartmentPrototype>())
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
