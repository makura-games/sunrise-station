using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoDeliverySystem : EntitySystem
{
    [Dependency] private PhotoStoreSystem _store = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;

    private sealed class Usage
    {
        public int Attempts;
        public long Bytes;
    }

    private readonly Dictionary<ICommonSession, Usage> _usage = new();
    private sealed class PendingRequest(EntityUid user, bool cached, TimeSpan expires)
    {
        public EntityUid User = user;
        public bool Cached = cached;
        public TimeSpan Expires = expires;
        public TimeSpan RetryAt;
    }

    private readonly Dictionary<(ICommonSession Session, PhotoLink Link), PendingRequest> _queue = new();
    private TimeSpan _resetAt;
    private long _sent;
    public int Pending => _queue.Count;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RequestPhotoEvent>(OnRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
        _players.PlayerStatusChanged += OnStatus;
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnStatus;
        base.Shutdown();
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        _queue.Clear();
        _usage.Clear();
        _sent = 0;
        _resetAt = default;
    }

    private void OnStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        _usage.Remove(args.Session);
        foreach (var key in _queue.Keys)
        {
            if (key.Session == args.Session)
                _queue.Remove(key);
        }
    }

    private Usage GetUsage(ICommonSession session)
    {
        if (_timing.RealTime >= _resetAt)
        {
            _sent = 0;
            _usage.Clear();
            _resetAt = _timing.RealTime + TimeSpan.FromSeconds(1);
        }

        if (!_usage.TryGetValue(session, out var usage))
            _usage.Add(session, usage = new Usage());
        return usage;
    }

    private void OnRequest(RequestPhotoEvent request, EntitySessionEventArgs args)
    {
        TryQueue(args.SenderSession, request.Link, request.Cached);
    }

    internal bool TryQueue(ICommonSession session, PhotoLink link, bool cached)
    {
        if (session.AttachedEntity is not { } user || ++GetUsage(session).Attempts > 32)
            return false;

        var key = (session, link);
        var expires = _timing.RealTime + TimeSpan.FromSeconds(4);
        if (_queue.TryGetValue(key, out var pending))
        {
            pending.User = user;
            pending.Cached &= cached;
            pending.Expires = expires;
            return true;
        }

        if (_queue.Count >= Math.Clamp(_cfg.GetCVar(SunriseCCVars.PhotoQueueSize), 0, 1024))
            return false;

        _queue.Add(key, new PendingRequest(user, cached, expires));
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var remaining = Math.Clamp(_cfg.GetCVar(SunriseCCVars.PhotoPerTick), 1, 128);
        foreach (var (key, pending) in _queue)
        {
            if (remaining == 0)
                break;

            var (session, link) = key;
            if (session.AttachedEntity != pending.User || _timing.RealTime >= pending.Expires)
            {
                _queue.Remove(key);
                continue;
            }

            if (_timing.RealTime < pending.RetryAt)
                continue;

            remaining--;
            // Проверяем права при выдаче, даже если у клиента уже есть копия.
            var result = _store.Read(pending.User, link);
            var usage = GetUsage(session);
            var bytes = pending.Cached || result == null ? 128 : result.Value.Bytes + 64;
            if (usage.Bytes + bytes > _cfg.GetCVar(SunriseCCVars.PhotoSessionBytes) ||
                _sent + bytes > _cfg.GetCVar(SunriseCCVars.PhotoServerBytes))
            {
                pending.RetryAt = _resetAt;
                continue;
            }

            _queue.Remove(key);
            usage.Bytes += bytes;
            _sent += bytes;
            RaiseNetworkEvent(new PhotoReplyEvent(link, result != null, pending.Cached ? null : result?.Scene), session);
        }
    }
}
