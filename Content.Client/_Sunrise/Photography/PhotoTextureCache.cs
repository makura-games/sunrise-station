using Robust.Client.Graphics;

namespace Content.Client._Sunrise.Photography;

// Кеш, открытые окна и ожидающие запросы удерживают кадр независимо друг от друга.
// Вытеснение записи не должно освобождать текстуру, которую ещё рисует окно.
internal sealed class PhotoFrame(byte[] data)
{
    private byte[]? _data = data;
    private IRenderTexture? _target;
    private int _references = 1;

    public Texture? Texture => _target?.Texture;

    public PhotoFrame Retain()
    {
        _references++;
        return this;
    }

    public void Release()
    {
        if (--_references != 0)
            return;

        _target?.Dispose();
        _target = null;
        _data = null;
    }

    public bool TryRender(PhotoRendererSystem renderer, IRenderHandle handle)
    {
        if (_data == null)
            return true;

        if (!renderer.TryRender(handle, _data, out _target))
            return false;

        _data = null;
        return true;
    }
}

internal sealed class PhotoTextureCache
{
    private const int Capacity = 16;
    private readonly Dictionary<Guid, PhotoFrame> _frames = new();
    private readonly LinkedList<Guid> _order = new();

    public PhotoFrame? Get(Guid id)
    {
        if (!_frames.TryGetValue(id, out var frame))
            return null;

        _order.Remove(id);
        _order.AddLast(id);
        return frame;
    }

    public PhotoFrame Add(Guid id, byte[] data)
    {
        if (_frames.Count == Capacity)
            Remove(_order.First!.Value);

        var frame = new PhotoFrame(data);
        _frames.Add(id, frame);
        _order.AddLast(id);
        return frame;
    }

    public void Remove(Guid id)
    {
        if (!_frames.Remove(id, out var frame))
            return;

        _order.Remove(id);
        frame.Release();
    }

    public void Clear()
    {
        foreach (var frame in _frames.Values)
            frame.Release();
        _frames.Clear();
        _order.Clear();
    }
}
