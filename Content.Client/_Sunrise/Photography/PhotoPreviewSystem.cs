using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.CustomControls;
using Content.Shared._Sunrise.Photography;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface.Controls;
using Content.Client._Sunrise.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Photography;

/// <summary>
/// Кеш экономит трафик. Даже при попадании в кеш ждём разрешения сервера на текущую ссылку.
/// </summary>
public sealed partial class PhotoPreviewSystem : EntitySystem
{
    private const int CacheSize = 16;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<Guid, PhotoSnapshot> _cache = new();
    private readonly Queue<Guid> _order = new();
    private readonly Dictionary<PhotoLink, (TimeSpan Until, PhotoSnapshot? Cached, Action<PhotoSnapshot?> Callback)> _pending = new();
    private PhotoPreviewWindow? _preview;
    private readonly HashSet<DefaultWindow> _windows = new();

    internal void OpenImage(PhotoLink link)
    {
        var window = new DefaultWindow
        {
            Title = Loc.GetString("photo-snapshot-view"),
            MinSize = new Vector2(600),
        };
        window.Contents.AddChild(new PhotoView(link, 288, immediate: true)
        {
            HorizontalExpand = true,
            VerticalExpand = true,
        });
        _windows.Add(window);
        window.OnClose += () => _windows.Remove(window);
        window.OpenCentered();
    }
    internal PhotoReplayControl? CurrentScene => _preview?.Contents.GetChild(0) is PhotoView view &&
        view.ChildCount > 0 ? view.GetChild(0) as PhotoReplayControl : null;

    private void Evict(PhotoLink link)
    {
        if (_cache.Remove(link.Id))
        {
            var count = _order.Count;
            while (count-- > 0)
            {
                var id = _order.Dequeue();
                if (id != link.Id)
                    _order.Enqueue(id);
            }
        }
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PhotoPreviewEvent>(args =>
        {
            if (args.Reload)
                Evict(args.Link);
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
        _pending.Clear();
        _cache.Clear();
        _order.Clear();
    }

    private void Open(PhotoLink link)
    {
        _preview?.Close();
        _preview = new PhotoPreviewWindow(link);
        _preview.OpenCentered();
    }

    private TimeSpan _nextThumbnail;

    internal bool TryRequestThumbnail(PhotoLink link, Action<PhotoSnapshot?> callback)
    {
        if (_pending.Count >= 4 || _timing.RealTime < _nextThumbnail)
            return false;

        _nextThumbnail = _timing.RealTime + TimeSpan.FromMilliseconds(100);
        Request(link, callback);
        return true;
    }

    internal void Request(PhotoLink link, Action<PhotoSnapshot?> callback)
    {
        if (_pending.TryGetValue(link, out var request))
        {
            request.Callback += callback;
            _pending[link] = request;
            return;
        }

        if (_pending.Count >= 32)
        {
            callback(null);
            return;
        }

        _cache.TryGetValue(link.Id, out var cached);
        _pending.Add(link, (_timing.RealTime + TimeSpan.FromSeconds(4), cached, callback));
        RaiseNetworkEvent(new RequestPhotoEvent(link, cached != null));
    }

    private void OnReply(PhotoReplyEvent args)
    {
        if (!_pending.Remove(args.Link, out var pending))
            return;

        var scene = args.Snapshot ?? pending.Cached;
        if (!args.Allowed || scene is not { Version: PhotoSnapshot.CurrentVersion, Size: PhotoSnapshot.Side })
        {
            pending.Callback(null);
            return;
        }

        if (_cache.TryAdd(args.Link.Id, scene))
        {
            _order.Enqueue(args.Link.Id);
            if (_order.Count > CacheSize)
                _cache.Remove(_order.Dequeue());
        }

        pending.Callback(scene);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        List<Action<PhotoSnapshot?>>? expired = null;
        foreach (var (link, request) in _pending)
        {
            if (_timing.RealTime < request.Until)
                continue;

            _pending.Remove(link);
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

internal sealed class PhotoThumbnail : ContainerButton
{
    public readonly PhotoLink Link;

    public PhotoThumbnail(PhotoLink link, int size)
    {
        Link = link;
        Margin = new Thickness(0, 4);
        HorizontalAlignment = HAlignment.Center;
        DefaultCursorShape = CursorShape.Hand;
        var border = new PanelContainer
        {
            HorizontalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Transparent,
                BorderColor = Color.Transparent,
                BorderThickness = new Thickness(2)
            }
        };

        var textureRect = new PhotoView(link, size)
        {
            HorizontalExpand = true,
        };

        border.AddChild(textureRect);
        AddChild(border);

        OnPressed += _ => IoCManager.Resolve<IEntityManager>().System<PhotoPreviewSystem>().OpenImage(Link);

        OnMouseEntered += _ =>
        {
            if (border.PanelOverride is StyleBoxFlat style)
            {
                style.BorderColor = Color.White.WithAlpha(0.4f);
            }
        };

        OnMouseExited += _ =>
        {
            if (border.PanelOverride is StyleBoxFlat style)
            {
                style.BorderColor = Color.Transparent;
            }
        };
    }
}

internal sealed class PhotoView : PanelContainer
{
    private readonly PhotoLink _link;
    private readonly Label _status = new() { Align = Label.AlignMode.Center };

    private readonly bool _immediate;
    private readonly PhotoPreviewSystem _photos = IoCManager.Resolve<IEntityManager>().System<PhotoPreviewSystem>();
    private bool _drawn;
    private bool _requested;
    private float _hidden;
    private int _generation;

    public PhotoView(PhotoLink link, int size, bool immediate = false)
    {
        _link = link;
        _immediate = immediate;
        MinSize = new System.Numerics.Vector2(size);
        _status.ClipText = true;
    }

    private void ResetPreview()
    {
        _generation++;
        _requested = false;
        _drawn = false;
        RemoveAllChildren();
        _status.Text = Loc.GetString("photo-snapshot-loading");
        AddChild(_status);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        ResetPreview();
        if (_immediate && VisibleInTree)
            RequestFullImage();
    }

    private void RequestFullImage()
    {
        var generation = _generation;
        _requested = true;
        _photos.Request(_link, scene =>
        {
            if (_generation == generation)
                ShowScene(scene);
        });
    }

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (!IsInsideTree)
            return;

        if (!VisibleInTree)
            ResetPreview();
        else if (_immediate && !_requested)
            RequestFullImage();
    }

    protected override void ExitedTree()
    {
        // Дочерний контрол должен получить ExitedTree и освободить карту и видеобуфер.
        _generation++;
        base.ExitedTree();
    }

    protected override void Draw(IRenderHandle handle)
    {
        base.Draw(handle);
        _drawn = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_immediate || !VisibleInTree)
            return;

        // При сворачивании Clyde пропускает отрисовку всего окна. Сохраняем состояние
        // последнего кадра, чтобы не выгружать превью и не запрашивать их заново.
        if (Window is { IsMinimized: true } or { Size.X: 0 } or { Size.Y: 0 })
            return;

        // Прокрутка отсекает невидимые элементы при отрисовке. Не создаём для них карты реплеев.
        if (!_drawn)
        {
            if (!_requested)
                return;

            _hidden += args.DeltaSeconds;
            if (_hidden > 1f)
                ResetPreview();
            return;
        }

        _hidden = 0;
        _drawn = false;
        if (_requested)
            return;

        var generation = _generation;
        _requested = _photos.TryRequestThumbnail(_link, scene =>
        {
            if (_generation == generation)
                ShowScene(scene);
        });
    }

    private void ShowScene(PhotoSnapshot? scene)
    {
        if (!IsInsideTree || !VisibleInTree)
            return;

        if (scene == null)
        {
            _status.Text = Loc.GetString("photo-snapshot-unavailable");
            return;
        }

        RemoveAllChildren();
        AddChild(new PhotoReplayControl(scene) { MinSize = MinSize });
    }
}
