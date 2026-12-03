using Content.Shared._Sunrise.AreaEffects;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects;

/// <summary>Применяет вложенные EntityEffect к сущностям вокруг цели согласно правилам выборки.</summary>
public sealed partial class SunriseAreaEffect : EntityEffectBase<SunriseAreaEffect>
{
    [DataField]
    public AreaEffectTargeting Targets = new();

    [DataField(required: true)]
    public EntityEffect[] Effects = [];

    /// <summary>Повторные выборки находят новые сущности, созданные предыдущим проходом, например каркасы стен.</summary>
    [DataField]
    public int Passes = 1;

}
