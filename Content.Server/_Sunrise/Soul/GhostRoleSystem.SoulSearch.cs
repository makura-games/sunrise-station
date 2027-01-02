using Content.Server.Ghost.Roles.Components;
using Content.Server.Ghost.Roles.Raffles;
using Content.Shared.Ghost.Roles.Raffles;

namespace Content.Server.Ghost.Roles;

public sealed partial class GhostRoleSystem
{
    /// <summary>Открывает розыгрыш на фиксированный срок от момента извлечения души.</summary>
    public void BeginSoulSearch(EntityUid uid, TimeSpan duration)
    {
        if (!TryComp<GhostRoleComponent>(uid, out var role))
            return;

        role.ReregisterOnGhost = false;
        var clamped = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
        var seconds = (uint) Math.Ceiling(clamped.TotalSeconds);
        role.RaffleConfig = new GhostRoleRaffleConfig(new GhostRoleRaffleSettings
        {
            InitialDuration = seconds,
            MaxDuration = seconds,
            JoinExtendsDurationBy = 0,
        });
        UpdateAllEui();
    }

    /// <summary>Первый кандидат может прийти позже начала поиска. Его заявка не продлевает срок.</summary>
    public void SetSoulRaffleDeadline(Entity<GhostRoleRaffleComponent> raffle, TimeSpan deadline)
    {
        var remaining = deadline - _timing.CurTime;
        raffle.Comp.Countdown = remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
    }

    /// <summary>Отменяет активный розыгрыш сосуда при ручной остановке поиска.</summary>
    public void CancelSoulSearch(EntityUid uid)
    {
        if (TryComp<GhostRoleRaffleComponent>(uid, out var raffle))
            RemoveRaffleAndUpdateEui(uid, raffle);
    }
}
