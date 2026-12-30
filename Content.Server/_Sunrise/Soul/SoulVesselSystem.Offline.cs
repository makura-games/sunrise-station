using Content.Server.Administration.Managers;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Soul;

public sealed partial class SoulVesselSystem
{
    // Отсрочка для отключившихся игроков: запоминает время обрыва связи и ищет замену тем, кто не вернулся.
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private IBanManager _bans = default!;

    private readonly Dictionary<NetUserId, TimeSpan> _disconnectedAt = new();

    private void InitializeOffline()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _disconnectedAt.Clear();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _disconnectedAt[args.Session.UserId] = _timing.CurTime;
        else if (args.NewStatus == SessionStatus.InGame)
            _disconnectedAt.Remove(args.Session.UserId);
    }

    /// <summary>Проверяет, что у разума есть игрок и он сейчас на сервере.</summary>
    internal bool IsConnected(MindComponent? mind)
    {
        return mind?.UserId is { } userId && _player.TryGetSessionById(userId, out var session) &&
               session.Status != SessionStatus.Disconnected;
    }

    /// <summary>Проверяет, что игрок отсутствует не меньше указанного срока.</summary>
    /// <remarks>Разум без игрока и игрок с неизвестным временем отключения считаются отсутствующими давно.</remarks>
    internal bool IsOfflineFor(MindComponent? mind, TimeSpan period)
    {
        if (IsConnected(mind))
            return false;

        return mind?.UserId is not { } userId || !_disconnectedAt.TryGetValue(userId, out var since) ||
               _timing.CurTime - since >= period;
    }

    /// <summary>Проверяет бан роли у игрока. Для отключённого игрока баны неизвестны, поэтому результат всегда false.</summary>
    internal bool IsRoleBanned(MindComponent mind, ProtoId<AntagPrototype> role)
    {
        return mind.UserId is { } userId && _player.TryGetSessionById(userId, out var session) &&
               _bans.IsRoleBanned(session, role);
    }

    private bool AreBansLoaded(MindComponent mind)
    {
        return mind.UserId is { } userId && _bans.GetAntagBans(userId) != null;
    }

    /// <summary>Имя игрока для журнала администратора, доступное и после его отключения.</summary>
    internal string GetPlayerName(MindComponent? mind)
    {
        return mind?.UserId is { } userId && _player.TryGetPlayerData(userId, out var data) ? data.UserName : "none";
    }

    /// <summary>Оставляет разум отключившегося игрока в сосуде и начинает следить за его возвращением.</summary>
    internal void WaitForOfflinePlayer(Entity<SoulVesselComponent?> vessel, TimeSpan period)
    {
        if (Resolve(vessel, ref vessel.Comp))
            vessel.Comp.OfflineGracePeriod = period;
    }

    private void UpdateOffline()
    {
        var query = EntityQueryEnumerator<SoulVesselComponent>();
        while (query.MoveNext(out var uid, out var vessel))
        {
            if (vessel.OfflineGracePeriod is not { } period)
                continue;

            if (!_mind.TryGetMind(uid, out var mindId, out var mind))
            {
                vessel.OfflineGracePeriod = null;
                continue;
            }

            if (IsConnected(mind))
            {
                // Баны отключённого игрока неизвестны при захвате, поэтому проверяем их после возвращения.
                if (vessel.CaptureRole is { } role)
                {
                    if (IsRoleBanned(mind, role))
                    {
                        ReplaceOfflineSoul((uid, vessel), mindId, mind);
                        continue;
                    }

                    // Баны загружаются из базы уже после подключения.
                    if (!AreBansLoaded(mind))
                        continue;
                }

                vessel.OfflineGracePeriod = null;
                continue;
            }

            if (IsOfflineFor(mind, period))
                ReplaceOfflineSoul((uid, vessel), mindId, mind);
        }
    }

    private void ReplaceOfflineSoul(Entity<SoulVesselComponent> vessel, EntityUid mindId, MindComponent mind)
    {
        var playerLog = GetPlayerName(mind);
        vessel.Comp.OfflineGracePeriod = null;
        if (!TryEvictMind(vessel, mindId, null))
            return;

        StartSearch(vessel.AsNullable());
        _adminLogger.Add(LogType.Mind, LogImpact.High,
            $"{ToPrettyString(vessel):vessel} evicted the captured player {playerLog} and is searching for a replacement");

        if (vessel.Comp.StartSearchPopup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup), vessel, PopupType.Medium);
    }
}
