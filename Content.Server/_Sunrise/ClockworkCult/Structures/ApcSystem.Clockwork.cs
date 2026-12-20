using Content.Shared._Sunrise.ClockworkCult.Components;

namespace Content.Server.Power.EntitySystems;

public sealed partial class ApcSystem
{
    /// <summary>Шестерня временно заменяет проверку доступа, сохраняя исходные права ЛКП.</summary>
    public bool CanOperateBreaker(EntityUid apc, EntityUid user)
    {
        return HasComp<IntegrationCogApcComponent>(apc)
            ? HasComp<ClockworkCultistComponent>(user)
            : _accessReader.IsAllowed(user, apc);
    }
}
