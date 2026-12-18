using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.Footprints;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.AlertLevel;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.BarSign;
using Content.Shared.Chemistry;
using Content.Shared.Construction.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Delivery;
using Content.Shared.Holiday;
using Content.Shared.IconSmoothing;
using Content.Shared.Light.Components;
using Content.Shared.Mech;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.SprayPainter.Prototypes;
using Content.Shared.Storage.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;
using System.Linq;
using System.Numerics;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoSceneBuilder
{
    private static readonly HashSet<Enum> ExtraTimeSpanAppearanceKeys = new();

    /// <summary>
    /// Регистрирует дополнительный ключ <see cref="TimeSpan"/>, который разрешено сохранять в снапшот внешности снимка.
    /// </summary>
    public static void RegisterTimeSpanAppearanceKey(Enum key)
    {
        ExtraTimeSpanAppearanceKeys.Add(key);
    }

    // Снимок живёт дольше исходной сущности. Сохраняем значения визуальных ключей
    // и отделяем изменяемые коллекции от состояния раунда.
    internal static AppearanceComponentState CaptureAppearance(AppearanceComponentState source)
    {
        var data = new Dictionary<Enum, object>(source.Data.Count);
        foreach (var (key, value) in source.Data)
        {
            object? visual = value switch
            {
                bool or Enum or Color or int or byte or float or Vector2 or Angle => value,
                string when key is HolidayVisuals.Holiday or RandomIconSmoothState.State
                    or FootprintVisualParameter.VisualState or PaintableVisuals.Prototype
                    or BarSignVisuals.BarSignPrototype or FireVisuals.FireDisplacement
                    or DamageVisualizerKeys.Displacement or FlatpackVisuals.Machine
                    or AtmosPipeLayerVisuals.Sprite or ExpendableLightVisuals.Behavior
                    or MechVisualLayers.Base or MechVisualLayers.Open or MechVisualLayers.Broken
                    or PdaVisuals.PdaType or PaperComponent.PaperVisuals.Stamp or ItemEnchantVisuals.OverlayState
                    or DisguiseVisuals.PrototypeId or DeliveryVisuals.JobIcon
                    or SolutionContainerVisuals.SolutionName or SolutionContainerVisuals.BaseOverride => value,
                ProtoId<AlertLevelPrototype> when key is AlertLevelDisplay.CurrentLevel => value,
                ResPath when key is ItemEnchantVisuals.OverlayRsi => value,
                TimeSpan when ExtraTimeSpanAppearanceKeys.Contains(key) => value,
                Dictionary<string, string> layers when key is AtmosPipeLayerVisuals.SpriteLayers =>
                    new Dictionary<string, string>(layers),
                ShowLayerData layers when key is StorageMapVisuals.InitLayers or StorageMapVisuals.LayerChanged =>
                    new ShowLayerData(new List<string>(layers.QueuedEntities)),
                _ => null,
            };

            if (visual != null)
                data.Add(key, visual);
        }

        // Изменения групп относятся к последнему тику. При восстановлении нужны все слои.
        if (source.Data.ContainsKey(DamageVisualizerKeys.DamageUpdateGroups))
            data[DamageVisualizerKeys.ForceUpdate] = true;
        return new AppearanceComponentState(data);
    }

    // DamageVisuals существует только на клиенте. Восстанавливаем его пороги по
    // прототипу, не передавая точные значения урона, его причины и сопротивления.
    internal DamageSpecifier? CaptureDamageVisuals(string prototype, DamageSpecifier damage)
    {
        var total = damage.GetTotal();
        if (total <= 0 ||
            VisualMapping(prototype, "DamageVisuals", "thresholds") is not { } config ||
            !config.TryGet<SequenceDataNode>("thresholds", out var thresholds))
            return null;

        var divisor = VisualMapping(prototype, "DamageVisuals", "damageDivisor") is { } scale &&
                      scale.TryGet<ValueDataNode>("damageDivisor", out var factor)
            ? FixedPoint2.New(factor.Value)
            : FixedPoint2.New(1);
        var visual = new DamageSpecifier();
        if (VisualMapping(prototype, "DamageVisuals", "trackAllDamage") is { } settings &&
            settings.TryGet<ValueDataNode>("trackAllDamage", out var track) &&
            bool.TryParse(track.Value, out var all) && all)
        {
            // Для трещин важна только сумма, тип повреждения визуализатор не читает.
            AddLayer("Blunt", total);
        }
        else if (VisualMapping(prototype, "DamageVisuals", "damageOverlayGroups") is { } groups &&
                 groups.TryGet<MappingDataNode>("damageOverlayGroups", out var overlays))
        {
            foreach (var group in overlays.Keys)
                AddGroup(group);
        }
        else if (VisualMapping(prototype, "DamageVisuals", "damageGroup") is { } single &&
                 single.TryGet<ValueDataNode>("damageGroup", out var name))
            AddGroup(name.Value);

        return visual.Empty ? null : visual;

        void AddGroup(string id)
        {
            if (_prototypes.TryIndex<DamageGroupPrototype>(id, out var group) &&
                damage.TryGetDamageInGroup(group, out var amount))
                AddLayer(group.DamageTypes.First(), amount);
        }

        void AddLayer(ProtoId<DamageTypePrototype> type, FixedPoint2 amount)
        {
            var visible = FixedPoint2.Zero;
            foreach (var node in thresholds)
            {
                if (node is not ValueDataNode value)
                    continue;
                var threshold = FixedPoint2.New(value.Value) * divisor;
                if (threshold > visible && amount >= threshold)
                    visible = threshold;
            }
            if (visible > 0)
                visual.DamageDict[type] = visible;
        }
    }
}
