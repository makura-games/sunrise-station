using JetBrains.Annotations;
using Robust.Shared.Configuration;

namespace Content.Server._Sunrise.Voting.Modules;

[ImplicitDataDefinitionForInheritors]
[MeansImplicitUse]
public abstract partial class GamePresetPoolCondition
{
    public abstract bool IsSatisfied(IConfigurationManager cfg);
}

public sealed partial class CVarBoolCondition : GamePresetPoolCondition
{
    [DataField(required: true)]
    public string CVar { get; private set; } = default!;

    [DataField(required: true)]
    public bool Value { get; private set; }

    public override bool IsSatisfied(IConfigurationManager cfg)
    {
        if (!cfg.IsCVarRegistered(CVar))
            return false;

        return cfg.GetCVar(CVar) is bool actual && actual == Value;
    }
}
