using Content.Shared.EntityConditions;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialArt")]
public sealed partial class MartialArtPrototype : IPrototype, IInheritingPrototype
{
    /// <summary>Уникальный идентификатор боевого искусства.</summary>
    [IdDataField] public string ID { get; private set; } = default!;
    /// <summary>Идентификаторы родительских боевых искусств для наследования.</summary>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialArtPrototype>))]
    public string[]? Parents { get; private set; }
    /// <summary>Определяет, что прототип служит только шаблоном для наследования.</summary>
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    /// <summary>Набор правил, значения которого используются для настроек, оставленных пустыми.</summary>
    [DataField(required: true)] public ProtoId<MartialRulesPrototype> Rules;
    /// <summary>Ключ локализации названия боевого искусства.</summary>
    [DataField(required: true)] public LocId Name;
    /// <summary>Переопределяет группу взаимоисключающих искусств; null использует значение из Rules.</summary>
    [DataField] public string? ExclusiveGroup;
    /// <summary>Переопределяет окно комбинации в секундах; null использует значение из Rules.</summary>
    [DataField] public float? ComboWindow;
    /// <summary>Переопределяет размер истории комбинации; null использует значение из Rules.</summary>
    [DataField] public int? HistorySize;
    /// <summary>Переопределяет расход действий комбинации; null использует значение из Rules.</summary>
    [DataField] public MartialConsume? Consume;
    /// <summary>Переопределяет события сброса истории; null использует значение из Rules, заданный список заменяет унаследованный.</summary>
    [DataField] public MartialReset[]? ResetOn;
    /// <summary>Общий перерыв после любой успешной серии школы в секундах.</summary>
    [DataField] public float SeriesCooldown;
    /// <summary>Допустимое семейство перчаток вместо голого кулака.</summary>
    [DataField] public string? GloveFamily;
    /// <summary>Разрешает разоружение себя пустой рукой для акробатического подъёма.</summary>
    [DataField] public bool EmptySelfDisarm;
    /// <summary>Особая способность школы, которая работает вне последовательностей ударов.</summary>
    [DataField] public MartialAbility? Ability;
    /// <summary>Накапливать силу приёма при попаданиях по неподвижному бойцу.</summary>
    [DataField] public bool ChargeWhileStill;
    /// <summary>Пауза между действиями для внезапного нападения в секундах.</summary>
    [DataField] public float? SurpriseDelay;
    /// <summary>Ссылки на доступные приёмы; заданный список заменяет унаследованный, а не дополняет его.</summary>
    [DataField] public ProtoId<MartialMovePrototype>[] Moves = [];
    /// <summary>Ссылки на пассивные способности; заданный список заменяет унаследованный, а не дополняет его.</summary>
    [DataField] public ProtoId<MartialPassivePrototype>[] Passives = [];
    /// <summary>Условия, которые нужно выполнить для изучения; заданный список заменяет унаследованный.</summary>
    [DataField] public EntityCondition[] LearnConditions = [];
}
