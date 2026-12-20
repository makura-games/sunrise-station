using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Popups;

/// <summary>
/// Общий индекс оформления плашек и безопасный выбор запасного стиля на сервере и клиенте.
/// </summary>
public sealed partial class SunriseFloatingPopupStyleSystem : EntitySystem
{
    public static readonly ProtoId<SunriseFloatingPopupStylePrototype> FallbackStyle = "SunriseFloatingPopupUnknown";

    private Dictionary<ProtoId<DamageTypePrototype>, ProtoId<SunriseFloatingPopupStylePrototype>> _damageStyles = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        RebuildIndex();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<SunriseFloatingPopupStylePrototype>())
            RebuildIndex();
    }

    /// <summary>
    /// Возвращает стиль типа урона либо нейтральное оформление для неизвестного типа.
    /// </summary>
    public SunriseFloatingPopupStylePrototype GetDamageStyle(ProtoId<DamageTypePrototype> damageType)
    {
        return _damageStyles.TryGetValue(damageType, out var style)
            ? ResolveStyle(style)
            : ProtoMan.Index(FallbackStyle);
    }

    /// <summary>
    /// Возвращает указанный стиль либо нейтральное оформление для неизвестного ID.
    /// </summary>
    public SunriseFloatingPopupStylePrototype ResolveStyle(ProtoId<SunriseFloatingPopupStylePrototype> style)
    {
        return !string.IsNullOrEmpty(style.Id) && ProtoMan.TryIndex(style, out var prototype)
            ? prototype
            : ProtoMan.Index(FallbackStyle);
    }

    private void RebuildIndex()
    {
        // Сначала проверяем новый индекс целиком: ошибочная перезагрузка не должна частично заменить рабочий.
        var index = new Dictionary<ProtoId<DamageTypePrototype>, ProtoId<SunriseFloatingPopupStylePrototype>>();
        foreach (var style in ProtoMan.EnumeratePrototypes<SunriseFloatingPopupStylePrototype>())
        {
            if (style.DamageType is not { } damageType)
                continue;

            if (!index.TryAdd(damageType, style.ID))
                throw new InvalidOperationException(
                    $"Floating popup styles '{index[damageType]}' and '{style.ID}' both map to damage type '{damageType}'.");
        }

        _damageStyles = index;
    }
}
