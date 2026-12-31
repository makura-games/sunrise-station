using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Components;

public enum MartialGrantMode : byte { Body, Equipped, Implant, Role }
public enum MartialReplacePolicy : byte { Reject, Override }

[RegisterComponent]
public sealed partial class SunriseGrantMartialArtComponent : Component
{
    /// <summary>Стиль, который предоставляет источник.</summary>
    [DataField(required: true)] public ProtoId<MartialArtPrototype> Style;
    /// <summary>Способ привязки источника к персонажу.</summary>
    [DataField] public MartialGrantMode GrantMode;
    /// <summary>Слоты экипировки, в которых действует источник. Пустой набор разрешает любой слот.</summary>
    [DataField] public HashSet<string> Slots = [];
    /// <summary>Ограничивает доступ приёмами и способностями без требования полного знания.</summary>
    [DataField] public bool Restricted;
    /// <summary>Приоритет источника при выборе активной школы.</summary>
    [DataField] public int Priority;
    /// <summary>Отзывает выданное знание при снятии предмета.</summary>
    [DataField] public bool RemoveOnUnequip = true;
    /// <summary>Правило замены другого стиля из той же группы.</summary>
    [DataField] public MartialReplacePolicy ReplacePolicy;

    /// <summary>Текущий получатель временного знания.</summary>
    public EntityUid? Recipient;
}
