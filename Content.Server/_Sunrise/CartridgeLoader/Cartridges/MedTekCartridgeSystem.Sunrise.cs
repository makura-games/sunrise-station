using Content.Server._Sunrise.Medical.Components;
using Content.Server.Medical.Components;
using Content.Shared.CartridgeLoader;
using Robust.Shared.Containers;

namespace Content.Server.CartridgeLoader.Cartridges;

public sealed partial class MedTekCartridgeSystem
{
    /* Расширение системы картриджа MedTek для установки модуля химического анализа крови. */

    /// <summary>
    /// Проверяет, является ли сущность картриджем MedTek, и устанавливает на него улучшение анализа крови.
    /// </summary>
    /// <param name="target">Целевая сущность (картридж или КПК с картриджами).</param>
    /// <param name="found">True, если найден хотя бы один картридж MedTek.</param>
    /// <param name="upgraded">True, если улучшение было успешно установлено хотя бы на один картридж.</param>
    public void TryUpgradeMedTek(EntityUid target, out bool found, out bool upgraded)
    {
        found = false;
        upgraded = false;

        // Если кликнули напрямую по картриджу MedTek
        if (HasComp<MedTekCartridgeComponent>(target))
        {
            found = true;
            if (!HasComp<BloodstreamCartridgeUpgradeComponent>(target))
            {
                EnsureComp<BloodstreamCartridgeUpgradeComponent>(target);
                upgraded = true;
            }

            return;
        }

        // Если кликнули по КПК с установленными картриджами
        if (!HasComp<CartridgeLoaderComponent>(target) ||
            !TryComp<ContainerManagerComponent>(target, out var containerManager))
            return;

        foreach (var container in containerManager.Containers.Values)
        {
            foreach (var itemUid in container.ContainedEntities)
            {
                if (!HasComp<MedTekCartridgeComponent>(itemUid))
                    continue;

                found = true;
                if (HasComp<BloodstreamCartridgeUpgradeComponent>(itemUid))
                    continue;

                EnsureComp<BloodstreamCartridgeUpgradeComponent>(itemUid);
                upgraded = true;
            }
        }

        if (found && upgraded)
        {
            var analyzer = EnsureComp<HealthAnalyzerComponent>(target);
            _healthAnalyzer.SetShowReagents(target, true, analyzer);
        }
    }
}
