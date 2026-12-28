using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Client.Players.PlayTimeTracking;
using Content.Shared._Sunrise.JoinNotices;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.JoinNotices;

/// <summary>
/// Контроллер универсальных входных уведомлений, задаваемых прототипами <see cref="JoinNoticePrototype"/>
/// и активируемых серверным CVar <see cref="SunriseCCVars.JoinNoticesIds"/>.
/// </summary>
public sealed partial class JoinNoticeUIController : UIController,
    IOnStateEntered<LobbyState>,
    IOnStateEntered<GameplayState>
{
    private const string QueueIdPrefix = "sunrise-join-notice:";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private JobRequirementsManager _jobRequirements = default!;
    [Dependency] private INetManager _netManager = default!;
    [Dependency] private JoinWindowQueueUIController _joinWindowQueue = default!;

    private readonly HashSet<string> _shownThisSession = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JoinNoticeWindow> _openWindows = new(StringComparer.Ordinal);

    protected override string SawmillName => "join_notices";

    public override void Initialize()
    {
        base.Initialize();

        _cfg.OnValueChanged(SunriseCCVars.JoinNoticesIds, _ => EnqueueConfiguredNotices());
        _netManager.Disconnect += OnDisconnected;
    }

    public void OnStateEntered(LobbyState state)
    {
        EnqueueConfiguredNotices();
    }

    public void OnStateEntered(GameplayState state)
    {
        EnqueueConfiguredNotices();
    }

    /// <summary>
    /// Открывает указанное уведомление вручную (например, из команды или кнопки интерфейса).
    /// </summary>
    public bool TryOpenNotice(string noticeId)
    {
        if (!_prototype.TryIndex<JoinNoticePrototype>(noticeId, out var proto))
            return false;

        _joinWindowQueue.Cancel(GetQueueId(proto.ID));
        return OpenWindow(proto, hash: null) != null;
    }

    private void EnqueueConfiguredNotices()
    {
        var ids = JoinNoticeStorage.ParseIds(_cfg.GetCVar(SunriseCCVars.JoinNoticesIds));
        foreach (var id in ids)
        {
            if (!_prototype.TryIndex<JoinNoticePrototype>(id, out var proto))
            {
                Log.Warning($"Configured joinNotice prototype '{id}' was not found.");
                continue;
            }

            if (!ShouldShow(proto, out var hash))
                continue;

            var capturedProto = proto;
            var capturedHash = hash;
            _joinWindowQueue.EnqueueWindow(
                GetQueueId(proto.ID),
                () => TryOpenQueuedNotice(capturedProto, capturedHash),
                proto.Priority,
                JoinNoticeStorage.ToQueueScope(proto.Scope));
        }
    }

    private BaseWindow? TryOpenQueuedNotice(JoinNoticePrototype proto, string hash)
    {
        // Пока открыты правила, сервер мог снять объявление.
        if (!JoinNoticeStorage.ParseIds(_cfg.GetCVar(SunriseCCVars.JoinNoticesIds)).Contains(proto.ID) ||
            _openWindows.ContainsKey(proto.ID) || !ShouldShow(proto, out var currentHash))
            return null;

        if (currentHash != hash)
            hash = currentHash;

        _shownThisSession.Add(proto.ID);
        if (proto.Frequency == JoinNoticeFrequency.OncePerContent)
            SaveSeenHash(proto.ID, hash);

        return OpenWindow(proto, hash);
    }

    private JoinNoticeWindow? OpenWindow(JoinNoticePrototype proto, string? hash)
    {
        if (_openWindows.TryGetValue(proto.ID, out var existing) && !existing.Disposed && existing.IsOpen)
        {
            existing.MoveToFront();
            return existing;
        }

        var window = UIManager.CreateWindow<JoinNoticeWindow>();
        window.Configure(proto);
        _openWindows[proto.ID] = window;

        window.OnClose += () =>
        {
            _openWindows.Remove(proto.ID);

            if (hash != null &&
                proto.Frequency == JoinNoticeFrequency.UntilDismissed &&
                window.DontShowAgainChecked)
            {
                SaveSeenHash(proto.ID, hash);
            }
        };

        window.OpenCentered();
        return window;
    }

    private bool ShouldShow(JoinNoticePrototype proto, out string hash)
    {
        hash = JoinNoticeStorage.ComputeHash(proto);

        if (!MatchesPlaytime(proto))
            return false;

        switch (proto.Frequency)
        {
            case JoinNoticeFrequency.OncePerContent:
            case JoinNoticeFrequency.UntilDismissed:
            {
                var seenMap = JoinNoticeStorage.ParseSeenMap(_cfg.GetCVar(SunriseCCVars.JoinNoticesSeen));
                if (seenMap.TryGetValue(proto.ID, out var seenHash) && seenHash == hash)
                    return false;

                return proto.Frequency == JoinNoticeFrequency.OncePerContent || !_shownThisSession.Contains(proto.ID);
            }
            case JoinNoticeFrequency.OncePerSession:
                return !_shownThisSession.Contains(proto.ID);
            case JoinNoticeFrequency.Always:
                return true;
            default:
                return true;
        }
    }

    private bool MatchesPlaytime(JoinNoticePrototype proto)
    {
        if (proto.MinPlaytimeMinutes <= 0 && proto.MaxPlaytimeMinutes <= 0)
            return true;

        var totalMinutes = _jobRequirements.FetchOverallPlaytime().TotalMinutes;
        if (proto.MinPlaytimeMinutes > 0 && totalMinutes < proto.MinPlaytimeMinutes)
            return false;

        if (proto.MaxPlaytimeMinutes > 0 && totalMinutes > proto.MaxPlaytimeMinutes)
            return false;

        return true;
    }

    private void SaveSeenHash(string id, string hash)
    {
        var seenMap = JoinNoticeStorage.ParseSeenMap(_cfg.GetCVar(SunriseCCVars.JoinNoticesSeen));
        seenMap[id] = hash;
        _cfg.SetCVar(SunriseCCVars.JoinNoticesSeen, JoinNoticeStorage.SerializeSeenMap(seenMap));
        _cfg.SaveToFile();
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        _shownThisSession.Clear();

        foreach (var window in new List<JoinNoticeWindow>(_openWindows.Values))
        {
            window.Close();
        }

        _openWindows.Clear();
    }

    private static string GetQueueId(string id)
    {
        return QueueIdPrefix + id;
    }
}
