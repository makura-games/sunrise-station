using Content.Server.Parallax;

namespace Content.Server._Sunrise.Parallax;

/// <summary>
/// Карта с биомом, чанки которой грузятся и выгружаются постепенно, а не все за один тик.
/// </summary>
[RegisterComponent, Access(typeof(BiomeSystem))]
public sealed partial class BiomeStreamingComponent : Component
{
    /// <summary>
    /// Сколько чанк ждёт без наблюдателей, прежде чем выгрузиться.
    /// </summary>
    [DataField, Access(Other = AccessPermissions.ReadWriteExecute)]
    public TimeSpan UnloadDelay = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Чанки, которые грузятся заранее и не выгружаются.
    /// </summary>
    [ViewVariables]
    public HashSet<Vector2i> PinnedChunks = new();

    /// <summary>
    /// Закреплённые чанки, которые ещё не загружены.
    /// </summary>
    [ViewVariables]
    public Queue<Vector2i> PreloadQueue = new();

    /// <summary>
    /// Загруженные чанки без наблюдателей и время, когда их заметили.
    /// </summary>
    [ViewVariables]
    public Dictionary<Vector2i, TimeSpan> IdleSince = new();

    /// <summary>
    /// Чанки, которые простояли без наблюдателей достаточно долго.
    /// </summary>
    [ViewVariables]
    public Queue<Vector2i> UnloadQueue = new();

    /// <summary>
    /// Время следующего поиска чанков без наблюдателей. Пауза карты его не сдвигает: чанки грузятся и на ней.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextUnloadScan;
}
