// ReSharper disable once CheckNamespace
namespace Content.Shared.Cargo.Prototypes;

public sealed partial class CargoBountyPrototype
{
    /// <summary>
    /// Предметные награды, выдаваемые дополнительно к деньгам за успешную сдачу задания.
    /// </summary>
    [DataField]
    public List<CargoBountyItemReward> ItemRewards = new();
}
