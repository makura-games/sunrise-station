using System.Globalization;
using Content.Client.DoAfter;
using Content.Client.Popups;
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
    [Dependency] private PopupSystem _popups = default!;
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
    public const float AppearanceTime = 0.14f;
    public const float FadeStart = 1.35f;
    public const float RowHeight = 24f;
    private const float GroupGap = 2f;
    public const int SourceRowLimit = 8;
    public const int GroupLimit = 128;

    private readonly List<PopupGroup> _groups = new();
    private SunriseFloatingPopupOverlay _overlay = default!;
    private float _layoutScale;
    private readonly Dictionary<EntityUid, float> _stackOffsets = new();
    private readonly Dictionary<EntityUid, PopupGroup> _olderGroups = new();
    private readonly Dictionary<ProtoId<SunriseFloatingPopupStylePrototype>, Texture?> _icons = new();

    /// <summary>
    /// Активные группы в порядке поступления, от старых к новым.
    /// </summary>
    public IReadOnlyList<PopupGroup> Groups => _groups;

    internal DoAfterOverlay? DoAfterBars =>
        _overlays.TryGetOverlay<DoAfterOverlay>(out var bars) ? bars : null;

    public override void Initialize()
    {
        base.Initialize();
        InitializeSettings();
        SubscribeNetworkEvent<SunriseFloatingPopupEvent>(OnPopup);
        SubscribeNetworkEvent<SunriseEmotePopupEvent>(OnEmotePopup);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Clear());
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<MapRemovedEvent>(OnMapRemoved);
        _client.RunLevelChanged += OnRunLevelChanged;
        _state.OnStateChanged += OnStateChanged;
        _replay.ReplayCheckpointReset += Clear;
        _replay.BeforeSetTick += Clear;
        _replay.AfterSetTick += Clear;
        _replay.ReplayPlaybackStopped += Clear;
        _overlay = new SunriseFloatingPopupOverlay(EntityManager, this, _resources, _config, _ui, _player);
        _overlays.AddOverlay(_overlay);
        _popups.Presenter = Settings.EnhancedText ? _overlay.Presenter : null;
    }

    public override void Shutdown()
    {
        _client.RunLevelChanged -= OnRunLevelChanged;
        _state.OnStateChanged -= OnStateChanged;
        _replay.ReplayCheckpointReset -= Clear;
        _replay.BeforeSetTick -= Clear;
        _replay.AfterSetTick -= Clear;
        _replay.ReplayPlaybackStopped -= Clear;
        _popups.Presenter = null;
        _overlays.RemoveOverlay<SunriseFloatingPopupOverlay>();
        Clear();
        _icons.Clear();
        base.Shutdown();
    }

    private void OnPopup(SunriseFloatingPopupEvent message)
    {
        if (!Settings.EnhancedDamage)
            return;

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

        var rows = BuildRows(message.Entries, Settings);
        if (rows.Count == 0)
            return;

        UpdateLayoutScale(_overlay.NumberScale);
        PopupGroup? group = null;
        if (message.DamageStartTick is { } start)
        {
            for (var i = _groups.Count - 1; i >= 0; i--)
            {
                if (_groups[i].DamageWindow != (message.Source, start))
                    continue;

                group = _groups[i];
                break;
            }
        }

        if (group == null)
        {
            group = new PopupGroup(sourceUid, rows.ToArray(), fallback)
            {
                Animate = Settings.DamageAnimations,
                DamageWindow = message.DamageStartTick is { } tick ? (message.Source, tick) : null,
            };
            _groups.Add(group);
        }
        else
        {
            // Сервер присылает полную сумму. Сохраняем возраст и положение уже видимой плашки.
            group.Rows = rows.ToArray();
            group.LastPosition = fallback ?? group.LastPosition;
            if (sourceUid.IsValid())
                group.Source = sourceUid;
        }

        _overlay.Presenter.Measure(group, _layoutScale);
        if (sourceUid.IsValid())
            TrimSource(sourceUid);
        while (_groups.Count > GroupLimit)
            _groups.RemoveAt(0);
        Reflow(group.DamageWindow != null ? group.Source : null);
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
        UpdateActions(frameTime);
        if (_groups.Count == 0)
            return;

        var removed = false;
        for (var i = _groups.Count - 1; i >= 0; i--)
        {
            var group = _groups[i];
            group.Age += frameTime / Settings.DamageDuration;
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
        _actions.Clear();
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

    internal void UpdateLayoutScale(float scale)
    {
        if (_layoutScale == scale)
            return;

        _layoutScale = scale;
        foreach (var group in _groups)
            _overlay.Presenter.Measure(group, scale);
        Reflow();
    }

    private void Reflow(EntityUid? immediateSource = null)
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

            if (!group.Animate || group.Source == immediateSource)
            {
                group.Offset = target;
                group.ShiftAge = AppearanceTime;
            }

            _stackOffsets[group.Source] = target + group.Layout.Height + GroupGap;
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

    internal List<PopupRow> BuildRows(SunriseFloatingPopupEntry[] entries, SunrisePopupSettings settings)
    {
        var rows = new List<PopupRow>(entries.Length);
        foreach (var entry in entries)
        {
            if (entry.Amount == 0 ||
                !settings.Healing && entry.Style.Id == "SunriseFloatingPopupHealing")
                continue;

            var style = _styles.ResolveStyle(entry.Style);
            var icon = ResolveIcon(style);
            var label = icon == null ? GetFallbackLabel(entry) : null;
            var amount = FormatAmount(entry.Amount, style.ShowPlusSign, settings.Fractions);
            rows.Add(new PopupRow(entry, style, label == null ? amount : label + " " + amount)
            {
                Label = label,
                Icon = icon,
                Sequence = rows.Count,
            });
        }

        rows.Sort(CompareRows);
        return rows;
    }

    internal System.Numerics.Vector2 GetSpriteAnchor(EntityUid subject, System.Numerics.Vector2 position,
        System.Numerics.Matrix3x2 matrix) => _overlay.GetAnchor(subject, position, matrix, Angle.Zero);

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
    private static string FormatAmount(FixedPoint2 amount, bool showPlusSign, bool fractions)
    {
        var value = amount.Float();
        var abs = MathF.Abs(value);
        var digits = fractions || abs < 1 ? 1 : 0;
        var rounded = abs < 0.05f ? 0.1f : MathF.Round(abs, digits, MidpointRounding.AwayFromZero);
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
        internal (NetEntity Source, uint Tick)? DamageWindow { get; init; }
        public EntityUid Source { get; internal set; } = source;
        public IReadOnlyList<PopupRow> Rows { get; internal set; } = rows;
        internal readonly SunrisePopupLayout Layout = new();
        public MapCoordinates? LastPosition { get; internal set; } = lastPosition;
        public float LastWorldHalfHeight { get; internal set; } = 0.5f;
        public float Age { get; internal set; }
        public float Offset { get; internal set; }
        public float TargetOffset { get; internal set; }
        internal float FromOffset;
        internal float ShiftAge;
        internal bool Animate = true;
        internal PopupGroup? Older;

        public float Alpha
        {
            get
            {
                if (Animate && DamageWindow == null && Age < AppearanceTime)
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

        public float Scale => !Animate || DamageWindow != null ? 1f : Age < AppearanceTime / 2
            ? MathHelper.Lerp(0.88f, 1.04f, Age / (AppearanceTime / 2))
            : MathHelper.Lerp(1.04f, 1f, Math.Clamp((Age - AppearanceTime / 2) / (AppearanceTime / 2), 0, 1));

        /// <summary>
        /// Открываем общую рамку целиком, когда предыдущая группа освободила место.
        /// </summary>
        public bool IsVisible => Older == null || Older.Offset - Offset >= Layout.Height * Scale + 1;
    }

    /// <summary>
    /// Подготовленная строка: данные события, оформление и текст без покадрового форматирования.
    /// </summary>
    public sealed class PopupRow(SunriseFloatingPopupEntry entry, SunriseFloatingPopupStylePrototype style, string text)
    {
        public SunriseFloatingPopupEntry Entry { get; } = entry;
        public SunriseFloatingPopupStylePrototype Style { get; } = style;
        public string Text { get; internal set; } = text;
        public string? Label { get; internal init; }
        public Texture? Icon { get; internal init; }
        internal int Sequence;
        internal float ContentWidth;
    }
}
