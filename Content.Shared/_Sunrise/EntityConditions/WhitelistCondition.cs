using Content.Shared.EntityConditions;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityConditions;

/// <summary>Проверяет соответствие сущности whitelist и отсутствие совпадений с blacklist.</summary>
public sealed partial class SunriseWhitelistCondition : EntityConditionBase<SunriseWhitelistCondition>
{
    [DataField]
    public EntityWhitelist? Whitelist;

    [DataField]
    public EntityWhitelist? Blacklist;

    public override string EntityConditionGuidebookText(IPrototypeManager prototype) => string.Empty;
}

public sealed partial class SunriseWhitelistConditionSystem : EntityConditionSystem<MetaDataComponent, SunriseWhitelistCondition>
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    protected override void Condition(Entity<MetaDataComponent> entity, ref EntityConditionEvent<SunriseWhitelistCondition> args)
    {
        args.Result = _whitelist.CheckBoth(entity.Owner, args.Condition.Blacklist, args.Condition.Whitelist);
    }
}
