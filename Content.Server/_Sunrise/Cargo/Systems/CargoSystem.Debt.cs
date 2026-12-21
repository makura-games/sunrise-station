using Content.Server._Sunrise.Cargo.Components;
using Content.Server.Chat.Systems;
using Content.Shared.Cargo.Components;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    [Dependency] private ChatSystem _chat = default!;

    private void InitializeDebt()
    {
        SubscribeLocalEvent<StationBankAccountComponent, ComponentStartup>(OnBankAccountStartup);
        SubscribeLocalEvent<StationDebtMonitorComponent, BankBalanceUpdatedEvent>(OnBankBalanceUpdated);
    }

    private void OnBankAccountStartup(Entity<StationBankAccountComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<StationDebtMonitorComponent>(ent);
        UpdateStationDebt(ent);
    }

    private void OnBankBalanceUpdated(Entity<StationDebtMonitorComponent> ent, ref BankBalanceUpdatedEvent args)
    {
        if (TryComp<StationBankAccountComponent>(ent, out var bank))
            UpdateStationDebt((ent.Owner, bank));
    }

    /// <summary>
    /// Returns whether any bank account on the station has a negative balance.
    /// </summary>
    public bool HasStationDebt(Entity<StationBankAccountComponent?> station)
    {
        if (!Resolve(station, ref station.Comp))
            return false;

        foreach (var balance in station.Comp.Accounts.Values)
        {
            if (balance < 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Synchronizes the station debt marker and announces debt state transitions.
    /// </summary>
    public void UpdateStationDebt(Entity<StationBankAccountComponent> station)
    {
        var inDebt = HasStationDebt(station.AsNullable());
        var wasInDebt = HasComp<StationDebtComponent>(station);
        if (inDebt == wasInDebt)
            return;

        if (inDebt)
            EnsureComp<StationDebtComponent>(station);
        else
            RemComp<StationDebtComponent>(station);

        var announcement = inDebt
            ? "pirate-research-data-siphon-debt-announcement"
            : "pirate-research-data-siphon-repaid-announcement";
        _chat.DispatchGlobalAnnouncement(
            Loc.GetString(announcement),
            sender: Loc.GetString("pirate-research-data-siphon-announcer"));

        var ev = new StationDebtChangedEvent(station, inDebt);
        RaiseLocalEvent(ref ev);
    }
}
