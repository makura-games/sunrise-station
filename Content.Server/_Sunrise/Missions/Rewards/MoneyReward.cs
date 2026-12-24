using Content.Server.Cargo.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions.Rewards;

/// <summary>
/// Деньги на счета станции.
/// </summary>
public sealed partial class MoneyReward : StationMissionReward
{
    [DataField(required: true)]
    public int Amount;

    /// <summary>
    /// Счёт, который получит всю сумму. Без значения она делится между отделами, как обычный доход карго.
    /// </summary>
    [DataField]
    public ProtoId<CargoAccountPrototype>? Account;

    public override void Apply(in StationMissionRewardArgs args)
    {
        if (!args.EntityManager.TryGetComponent<StationBankAccountComponent>(args.Station, out var bank))
            return;

        var cargo = args.EntityManager.System<CargoSystem>();
        if (Account is not { } account)
            cargo.UpdateBankAccount(
                (args.Station, bank),
                Amount,
                cargo.CreateAccountDistribution((args.Station, bank)));
        else if (cargo.TryGetAccount((args.Station, bank), account, out _))
            cargo.UpdateBankAccount((args.Station, bank), Amount, account);
    }
}
