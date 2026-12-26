using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client.Clickable;

public partial interface IClickMapManager
{
    /// <summary>
    /// Карта прозрачности текстуры или null, если её нет.
    /// </summary>
    internal ClickMapFrame? GetFrame(Texture texture);

    /// <summary>
    /// Карта прозрачности одного кадра RSI или null, если такого кадра нет.
    /// </summary>
    internal ClickMapFrame? GetFrame(RSI rsi, RSI.StateId state, RsiDirection dir, int frame);
}

internal sealed partial class ClickMapManager
{
    public ClickMapFrame? GetFrame(Texture texture)
    {
        return _textureMaps.TryGetValue(texture, out var map) ? new ClickMapFrame(map, Vector2i.Zero, map.Size) : null;
    }

    public ClickMapFrame? GetFrame(RSI rsi, RSI.StateId state, RsiDirection dir, int frame)
    {
        if (!_rsiMaps.TryGetValue(rsi, out var data) ||
            !data.Offsets.TryGetValue(state, out var offsets) ||
            (uint) dir >= offsets.Length ||
            (uint) frame >= offsets[(int) dir].Length)
            return null;

        return new ClickMapFrame(data.ClickMap, offsets[(int) dir][frame], rsi.Size);
    }
}
