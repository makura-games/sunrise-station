using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;
using static Robust.Shared.Localization.Loc;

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

    /// <summary>
    /// Требование запрета определённых черт для должности или отдела с выводом только тех черт, которые выбраны у персонажа.
    /// </summary>
    [Serializable, NetSerializable]
    public sealed partial class FilteredTraitsRequirement : JobRequirement
    {
        [DataField(required: true)]
        public HashSet<ProtoId<TraitPrototype>> Traits = new();

        public override bool Check(
            IEntityManager entManager,
            IPrototypeManager protoManager,
            HumanoidCharacterProfile? profile,
            IReadOnlyDictionary<string, TimeSpan> playTimes,
            string? protoId,
            string[] sponsorPrototypes,
            [NotNullWhen(false)] out FormattedMessage? reason)
        {
            reason = null;
            if (profile is null)
                return true;

            var blocked = Traits
                .Where(t => profile.TraitPreferences.Contains(t))
                .Select(t => GetString(protoManager.Index(t).Name))
                .ToList();

            if (blocked.Count == 0)
                return true;

            reason = FormattedMessage.FromMarkupPermissive(
                $"{GetString("role-timer-blacklisted-traits")}\n[color=yellow]{string.Join(", ", blocked)}[/color]");
            return false;
        }
    }


}
