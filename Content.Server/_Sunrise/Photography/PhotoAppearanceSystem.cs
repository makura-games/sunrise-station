using Content.Shared._Sunrise.Humanoid;
using Content.Shared.Sprite;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.ComponentTrees;
using Robust.Server.GameObjects;
using Content.Shared.Body;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Item;
using Content.Shared.Standing;
using Robust.Shared.GameStates;
using Robust.Shared.Timing;
using Content.Shared.Stacks;
using Content.Shared.Mobs.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Wall;
using Content.Shared._Sunrise.Footprints;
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
using System.Linq;
using System.Numerics;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoAppearanceSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    internal ComponentChange[] CaptureState(EntityUid uid, string? prototype, GameTick tick)
    {
        var changes = new List<ComponentChange>();
        void Capture<T>() where T : Component, new()
        {
            if (!TryComp<T>(uid, out var component) || !component.NetSyncEnabled)
                return;

            var state = EntityManager.GetComponentState(EntityManager.EventBus, component, null, GameTick.Zero);
            if (state == null)
                return;

            if (state is HumanoidProfileComponent.HumanoidProfileComponent_AutoState profile)
            {
                profile.Voice = Content.Shared.Preferences.HumanoidCharacterProfile.DefaultVoice;
                profile.Age = 18;
            }

            if (state is SunriseHumanoidProfileComponent.SunriseHumanoidProfileComponent_AutoState sunrise)
                sunrise.TtsVoice = SunriseHumanoidProfileDefaults.DefaultVoice;

            // Ссылка на действие выбора шасси относится к живому миру и не нужна для спрайта.
            if (state is BorgSwitchableTypeComponent.BorgSwitchableTypeComponent_AutoState chassis)
                chassis.SelectTypeAction = null;

            // В произвольном Appearance могут быть ссылки на другие сущности, имена и содержимое интерфейсов.
            if (state is AppearanceComponentState appearance)
                state = CaptureAppearance(appearance);

            if (state is DamageableComponentState damage)
            {
                if (prototype == null || CaptureDamageVisuals(prototype, damage.Damage) is not { } visual)
                    return;
                state = new DamageableComponentState(visual, null, damage.Displacement);
            }

            changes.Add(new ComponentChange(_factory.GetRegistration<T>().NetID!.Value, state, tick));
        }

        Capture<PointLightComponent>();
        Capture<OccluderComponent>();
        if (prototype != null && prototype == MetaData(uid).EntityPrototype?.ID)
        {
            // Полные состояния без дельт. Контейнеры и родители восстанавливаются отдельно,
            // чтобы обработчики реплея никогда не разрешали ссылки в сетевом мире раунда.
            Capture<AppearanceComponent>();
            Capture<DamageableComponent>();
            Capture<BorgSwitchableTypeComponent>();
            Capture<WallMountComponent>();
            Capture<HumanoidProfileComponent>();
            Capture<SunriseHumanoidProfileComponent>();
            Capture<SunriseHumanoidBaseLayersComponent>();
            Capture<ScaleVisualsComponent>();
            Capture<VisualOrganComponent>();
            Capture<VisualOrganMarkingsComponent>();
            Capture<HideableHumanoidLayersComponent>();
            Capture<InventoryComponent>();
            Capture<HandsComponent>();
            Capture<ClothingComponent>();
            Capture<ItemComponent>();
            Capture<StandingStateComponent>();
            Capture<MobStateComponent>();
            Capture<StackComponent>();
            if (TryComp<DoorComponent>(uid, out var door) && door.CurrentlyCrushing.Count == 0)
                Capture<DoorComponent>();
        }

        return changes.ToArray();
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
                    or PdaVisuals.PdaType or PaperComponent.PaperVisuals.Stamp
                    or DeliveryVisuals.JobIcon
                    or SolutionContainerVisuals.SolutionName or SolutionContainerVisuals.BaseOverride => value,
                ProtoId<AlertLevelPrototype> when key is AlertLevelDisplay.CurrentLevel => value,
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
