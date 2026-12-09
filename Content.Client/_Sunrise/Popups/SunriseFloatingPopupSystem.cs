using System.Globalization;
using Content.Shared._Sunrise.Popups;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Robust.Client;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.Replays.Playback;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Хранит группы числовых плашек и их общую анимацию для клиентского overlay.
/// </summary>
public sealed partial class SunriseFloatingPopupSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IReplayPlaybackManager _replay = default!;
    [Dependency] private SunriseFloatingPopupStyleSystem _styles = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    public const float Lifetime = 1.9f;
    public const float AppearanceTime = 0.24f;
    public const float FadeStart = 1.35f;
    public const float RowHeight = 26f;
    public const float RowStride = 30f;
    public const int SourceRowLimit = 8;
    public const int GroupLimit = 128;

    private readonly List<PopupGroup> _groups = new();
    private readonly Dictionary<EntityUid, float> _stackOffsets = new();
    private readonly Dictionary<EntityUid, PopupGroup> _olderGroups = new();
    private readonly Dictionary<ProtoId<SunriseFloatingPopupStylePrototype>, Texture?> _icons = new();

    /// <summary>
    /// Активные группы в порядке поступления, от старых к новым.
    /// </summary>
    public IReadOnlyList<PopupGroup> Groups => _groups;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SunriseFloatingPopupEvent>(OnPopup);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Clear());
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<MapRemovedEvent>(OnMapRemoved);
        _client.RunLevelChanged += OnRunLevelChanged;
        _state.OnStateChanged += OnStateChanged;
        _replay.ReplayCheckpointReset += Clear;
        _replay.BeforeSetTick += Clear;
        _replay.AfterSetTick += Clear;
        _replay.ReplayPlaybackStopped += Clear;
        _overlays.AddOverlay(new SunriseFloatingPopupOverlay(EntityManager, this, _resources, _config, _ui, _player));
    }

    public override void Shutdown()
    {
        _client.RunLevelChanged -= OnRunLevelChanged;
        _state.OnStateChanged -= OnStateChanged;
        _replay.ReplayCheckpointReset -= Clear;
        _replay.BeforeSetTick -= Clear;
        _replay.AfterSetTick -= Clear;
        _replay.ReplayPlaybackStopped -= Clear;
        _overlays.RemoveOverlay<SunriseFloatingPopupOverlay>();
        Clear();
        _icons.Clear();
        base.Shutdown();
    }

    private void OnPopup(SunriseFloatingPopupEvent message)
    {
        var hasSource = TryGetEntity(message.Source, out var source) && !TerminatingOrDeleted(source.Value);
        var fallback = message.FallbackPosition is { } pos && pos.MapId != MapId.Nullspace
            ? pos
            : (MapCoordinates?)null;
        if (!hasSource && fallback == null)
            return;

        var sourceUid = hasSource ? source!.Value : EntityUid.Invalid;
        if (hasSource &&
            _xformQuery.TryGetComponent(sourceUid, out var xform) &&
            xform.MapID != MapId.Nullspace)
        {
            fallback = _transform.GetMapCoordinates(sourceUid, xform);
        }

        var rows = new List<PopupRow>(message.Entries.Length);
        foreach (var entry in message.Entries)
        {
            if (entry.Amount == 0)
                continue;

            var style = _styles.ResolveStyle(entry.Style);
            var icon = ResolveIcon(style);
            var label = icon == null && style.Glyph == SunriseFloatingPopupGlyph.None
                ? GetFallbackLabel(entry)
                : null;
            var amount = FormatAmount(entry.Amount, style.ShowPlusSign);
            rows.Add(new PopupRow(entry, style, label == null ? amount : label + " " + amount)
            {
                Label = label,
                Icon = icon,
                Sequence = rows.Count,
            });
        }

        if (rows.Count == 0)
            return;

        rows.Sort(CompareRows);
        _groups.Add(new PopupGroup(sourceUid, rows.ToArray(), fallback));
        if (sourceUid.IsValid())
            TrimSource(sourceUid);
        while (_groups.Count > GroupLimit)
            _groups.RemoveAt(0);
        Reflow();
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel is not (ClientRunLevel.InGame or ClientRunLevel.SinglePlayerGame))
            Clear();
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        Clear();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<SunriseFloatingPopupStylePrototype>())
            return;
        Clear();
        _icons.Clear();
    }

    private void OnMapRemoved(MapRemovedEvent args)
    {
        var removed = false;
        for (var i = _groups.Count - 1; i >= 0; i--)
        {
            if (_groups[i].LastPosition?.MapId != args.MapId)
                continue;
            _groups.RemoveAt(i);
            removed = true;
        }

        if (removed)
            Reflow();
    }

    /// <summary>
    /// Возвращает текущую позицию источника только на указанной карте, исключая удалённые и вышедшие из PVS сущности.
    /// </summary>
    public bool TryGetSourcePosition(EntityUid source, MapId map, out MapCoordinates position)
    {
        position = default;
        if (TerminatingOrDeleted(source) ||
            !_xformQuery.TryGetComponent(source, out var transform) ||
            transform.MapID == MapId.Nullspace ||
            transform.MapID != map ||
            !_metaQuery.TryGetComponent(source, out var metadata) ||
            (metadata.Flags & MetaDataFlags.Detached) != 0)
            return false;

        position = _transform.GetMapCoordinates(source, transform);
        return true;
    }

    /// <summary>
    /// Возвращает позицию группы: актуальную у живой сущности или последнюю сохранённую при удалении/выходе из PVS.
    /// </summary>
    public bool TryGetGroupPosition(PopupGroup group, MapId map, out MapCoordinates position)
    {
        if (group.Source.IsValid() && TryGetSourcePosition(group.Source, map, out position))
        {
            group.LastPosition = position;
            return true;
        }

        if (group.LastPosition is { } last && last.MapId == map)
        {
            position = last;
            return true;
        }

        position = default;
        return false;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_groups.Count == 0)
            return;

        var removed = false;
        for (var i = _groups.Count - 1; i >= 0; i--)
        {
            var group = _groups[i];
            group.Age += frameTime;
            var hasAliveSource = group.Source.IsValid() && !TerminatingOrDeleted(group.Source);
            if (hasAliveSource &&
                _xformQuery.TryGetComponent(group.Source, out var xform) &&
                xform.MapID != MapId.Nullspace)
            {
                group.LastPosition = _transform.GetMapCoordinates(group.Source, xform);
            }

            if (group.Age < Lifetime && (hasAliveSource || group.LastPosition != null))
                continue;

            _groups.RemoveAt(i);
            removed = true;
        }

        if (removed)
            Reflow();

        foreach (var group in _groups)
        {
            group.ShiftAge = MathF.Min(AppearanceTime, group.ShiftAge + frameTime);
            var fraction = group.ShiftAge / AppearanceTime;
            var eased = fraction * fraction * (3 - 2 * fraction);
            group.Offset = MathHelper.Lerp(group.FromOffset, group.TargetOffset, eased);
        }
    }

    private void Clear()
    {
        _groups.Clear();
        _stackOffsets.Clear();
        _olderGroups.Clear();
    }

    private void TrimSource(EntityUid source)
    {
        var rowCount = 0;
        var discardOlder = false;
        for (var i = _groups.Count - 1; i >= 0; i--)
        {
            var group = _groups[i];
            if (group.Source != source)
                continue;
            if (discardOlder || rowCount != 0 && rowCount + group.Rows.Count > SourceRowLimit)
            {
                discardOlder = true;
                _groups.RemoveAt(i);
            }
            else
                rowCount += group.Rows.Count;
        }
    }

    private void Reflow()
    {
        _stackOffsets.Clear();
        for (var i = _groups.Count - 1; i >= 0; i--)
        {
            var group = _groups[i];
            if (!group.Source.IsValid())
            {
                group.TargetOffset = 0;
                continue;
            }

            _stackOffsets.TryGetValue(group.Source, out var target);
            if (group.TargetOffset != target)
            {
                group.FromOffset = group.Offset;
                group.TargetOffset = target;
                group.ShiftAge = 0;
            }

            _stackOffsets[group.Source] = target + group.Rows.Count * RowStride;
        }

        _olderGroups.Clear();
        foreach (var group in _groups)
        {
            if (!group.Source.IsValid())
            {
                group.Older = null;
                continue;
            }

            group.Older = _olderGroups.GetValueOrDefault(group.Source);
            _olderGroups[group.Source] = group;
        }
    }

    private Texture? ResolveIcon(SunriseFloatingPopupStylePrototype style)
    {
        if (style.Icon == null)
            return null;
        if (_icons.TryGetValue(style.ID, out var cached))
            return cached;
        var icon = _sprite.Frame0(style.Icon);
        _icons[style.ID] = icon;
        return icon;
    }

    private string GetFallbackLabel(SunriseFloatingPopupEntry entry)
    {
        return entry.DamageType is { } damageType &&
               !string.IsNullOrEmpty(damageType.Id) &&
               ProtoMan.TryIndex(damageType, out var damage)
            ? damage.LocalizedName
            : Loc.GetString("sunrise-floating-popup-unknown");
    }

    /// <summary>
    /// Округляет число до 1 знака после запятой, сохраняя ненулевой минимум 0.1 и управляя знаком «+».
    /// </summary>
    private static string FormatAmount(FixedPoint2 amount, bool showPlusSign)
    {
        var value = amount.Float();
        var abs = MathF.Abs(value);
        var rounded = abs < 0.05f ? 0.1f : MathF.Round(abs, 1, MidpointRounding.AwayFromZero);
        var formatted = rounded.ToString("0.#", CultureInfo.InvariantCulture);

        if (value < 0)
            return "-" + formatted;

        return showPlusSign ? "+" + formatted : formatted;
    }

    private static int CompareRows(PopupRow left, PopupRow right)
    {
        var order = left.Style.Order.CompareTo(right.Style.Order);
        if (order != 0)
            return order;
        order = string.Compare(left.Entry.DamageType?.Id, right.Entry.DamageType?.Id, StringComparison.Ordinal);
        return order != 0 ? order : left.Sequence.CompareTo(right.Sequence);
    }

    /// <summary>
    /// Группа строк одного события с общим временем жизни и смещением в столбике.
    /// </summary>
    public sealed class PopupGroup(EntityUid source, PopupRow[] rows, MapCoordinates? lastPosition = null)
    {
        public EntityUid Source { get; } = source;
        public IReadOnlyList<PopupRow> Rows { get; } = rows;
        public MapCoordinates? LastPosition { get; internal set; } = lastPosition;
        public float LastWorldHalfHeight { get; internal set; } = 0.5f;
        public float Age { get; internal set; }
        public float Offset { get; internal set; }
        public float TargetOffset { get; internal set; }
        internal float FromOffset;
        internal float ShiftAge;
        internal PopupGroup? Older;

        public float Alpha
        {
            get
            {
                if (Age < AppearanceTime)
                {
                    var t = Math.Clamp(Age / AppearanceTime, 0, 1);
                    return t * t * (3 - 2 * t);
                }

                if (Age <= FadeStart)
                    return 1f;

                var fade = Math.Clamp((Age - FadeStart) / (Lifetime - FadeStart), 0, 1);
                return 1f - fade * fade * (3 - 2 * fade);
            }
        }

        public float Scale => Age < AppearanceTime / 2
            ? MathHelper.Lerp(0.88f, 1.04f, Age / (AppearanceTime / 2))
            : MathHelper.Lerp(1.04f, 1f, Math.Clamp((Age - AppearanceTime / 2) / (AppearanceTime / 2), 0, 1));

        /// <summary>
        /// При сдвиге старых групп новые строки открываются только в освободившемся месте, без наложения текста.
        /// </summary>
        public bool IsRowVisible(int index)
        {
            var available = Older == null ? float.PositiveInfinity : Older.Offset - Offset - 1;
            return (Rows.Count - 1 - index) * RowStride + RowHeight * Scale <= available;
        }
    }

    /// <summary>
    /// Подготовленная строка: данные события, оформление и текст без покадрового форматирования.
    /// </summary>
    public sealed class PopupRow(SunriseFloatingPopupEntry entry, SunriseFloatingPopupStylePrototype style, string text)
    {
        public SunriseFloatingPopupEntry Entry { get; } = entry;
        public SunriseFloatingPopupStylePrototype Style { get; } = style;
        public string Text { get; } = text;
        public string? Label { get; internal init; }
        public Texture? Icon { get; internal init; }
        internal int Sequence;
    }
}
