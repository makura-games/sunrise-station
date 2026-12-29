using System.Numerics;
using Robust.Client.UserInterface.CustomControls;
using Content.Shared._Sunrise.Photography;
using Content.Shared.GameTicking;
using Content.Client._Sunrise.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Photography;

/// <summary>
/// Кеш экономит трафик. Даже при попадании в кеш ждём разрешения сервера на текущую ссылку.
/// </summary>
public sealed partial class PhotoPreviewSystem : EntitySystem
{
    private const int MaxPending = 32;
    [Dependency] private IGameTiming _timing = default!;

    private readonly PhotoTextureCache _cache = new();
    private readonly Dictionary<PhotoLink, PendingRequest> _pending = new();

    private sealed class PendingRequest(TimeSpan until, PhotoFrame? cached, Action<PhotoFrame?> callback)
    {
        public TimeSpan Until = until;
        public readonly PhotoFrame? Cached = cached;
        public Action<PhotoFrame?> Callback = callback;
        public bool Retried;
    }

    private PhotoPreviewWindow? _preview;
    private readonly HashSet<DefaultWindow> _windows = new();

    internal void OpenImage(PhotoLink link)
    {
        var window = new PhotoPreviewWindow(link) { MinSize = new Vector2(600) };
        _windows.Add(window);
        window.OnClose += () => _windows.Remove(window);
        window.OpenCentered();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PhotoPreviewEvent>(args =>
        {
            if (args.Reload)
                _cache.Remove(args.Link.Id);
            Open(args.Link);
        });
        SubscribeNetworkEvent<PhotoReplyEvent>(OnReply);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Clear());
    }

    private void Clear()
    {
        foreach (var window in new List<DefaultWindow>(_windows))
            window.Close();
        _windows.Clear();
        _preview?.Close();
        _preview = null;
        _nextThumbnail = TimeSpan.Zero;
        foreach (var request in _pending.Values)
            request.Cached?.Release();
        _pending.Clear();
        _cache.Clear();
    }

    private void Open(PhotoLink link)
    {
        _preview?.Close();
        _preview = new PhotoPreviewWindow(link);
        _preview.OpenCentered();
    }

    private TimeSpan _nextThumbnail;

    internal bool TryRequestThumbnail(PhotoLink link, Action<PhotoFrame?> callback)
    {
        if (_pending.Count >= 4 || _timing.RealTime < _nextThumbnail)
            return false;

        _nextThumbnail = _timing.RealTime + TimeSpan.FromMilliseconds(100);
        Request(link, callback);
        return true;
    }

    internal void Request(PhotoLink link, Action<PhotoFrame?> callback)
    {
        if (_pending.TryGetValue(link, out var request))
        {
            request.Callback += callback;
            return;
        }

        if (_pending.Count >= MaxPending)
        {
            callback(null);
            return;
        }

        var cached = _cache.Get(link.Id)?.Retain();
        _pending.Add(link, new PendingRequest(_timing.RealTime + PhotoLimits.RequestTimeout, cached, callback));
        RaiseNetworkEvent(new RequestPhotoEvent(link, cached != null));
    }

    private void OnReply(PhotoReplyEvent args)
    {
        if (!_pending.Remove(args.Link, out var pending))
            return;

        try
        {
            if (!args.Allowed)
            {
                pending.Callback(null);
                return;
            }

            var frame = pending.Cached ?? _cache.Get(args.Link.Id);
            if (frame == null && args.Data is { Length: > 0 and <= PhotoSnapshot.MaxBytes } data)
                frame = _cache.Add(args.Link.Id, data);

            pending.Callback(frame);
        }
        finally
        {
            pending.Cached?.Release();
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        List<Action<PhotoFrame?>>? expired = null;
        foreach (var (link, request) in _pending)
        {
            if (_timing.RealTime < request.Until)
                continue;

            if (!request.Retried)
            {
                request.Retried = true;
                request.Until = _timing.RealTime + PhotoLimits.RequestTimeout;
                RaiseNetworkEvent(new RequestPhotoEvent(link, request.Cached != null));
                continue;
            }

            _pending.Remove(link);
            request.Cached?.Release();
            (expired ??= []).Add(request.Callback);
        }

        if (expired == null)
            return;

        foreach (var callback in expired)
            callback(null);
    }

    public override void Shutdown()
    {
        Clear();
        base.Shutdown();
    }
}
