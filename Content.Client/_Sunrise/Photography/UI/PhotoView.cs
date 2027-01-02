using System.Numerics;
using Robust.Shared.Timing;
using Content.Shared._Sunrise.Photography;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Photography;

internal sealed class PhotoView : PanelContainer
{
    private readonly PhotoLink _link;
    private readonly Label _status = new() { Align = Label.AlignMode.Center };

    private readonly bool _immediate;
    private readonly PhotoPreviewSystem _photos = IoCManager.Resolve<IEntityManager>().System<PhotoPreviewSystem>();
    private readonly PhotoRendererSystem _renderer = IoCManager.Resolve<IEntityManager>().System<PhotoRendererSystem>();
    private PhotoFrame? _frame;
    private bool _drawn;
    private bool _requested;
    private float _hidden;
    private int _generation;

    public PhotoView(PhotoLink link, int size, bool immediate = false)
    {
        _link = link;
        _immediate = immediate;
        MinSize = new Vector2(size);
        _status.ClipText = true;
        AddChild(_status);
    }

    private void ResetPreview()
    {
        _frame?.Release();
        _frame = null;
        _generation++;
        _requested = false;
        _drawn = false;
        _status.Visible = true;
        _status.Text = Loc.GetString("photo-snapshot-loading");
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
        _frame?.Release();
        _frame = null;
        _generation++;
        base.ExitedTree();
    }

    protected override void Draw(IRenderHandle handle)
    {
        base.Draw(handle);
        _drawn = true;
        if (_frame == null || !_frame.TryRender(_renderer, handle))
            return;

        if (_frame.Texture == null)
        {
            _status.Text = Loc.GetString("photo-snapshot-unavailable");
            return;
        }

        _status.Visible = false;
        var extent = new Vector2(Math.Min(PixelSize.X, PixelSize.Y));
        var origin = Vector2.Round(((Vector2) PixelSize - extent) / 2);
        handle.DrawingHandleScreen.DrawTextureRect(_frame.Texture, UIBox2.FromDimensions(origin, extent));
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

    private void ShowScene(PhotoFrame? scene)
    {
        if (!IsInsideTree || !VisibleInTree)
            return;

        if (scene == null)
        {
            _status.Text = Loc.GetString("photo-snapshot-unavailable");
            return;
        }

        _frame = scene.Retain();
    }
}
