using System.Linq;
using Content.Shared.EntityConditions;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialPassive")]
public sealed partial class MartialPassivePrototype : IPrototype, IInheritingPrototype
{
    /// <summary>Уникальный идентификатор пассивной способности.</summary>
    [IdDataField] public string ID { get; private set; } = default!;
    /// <summary>Идентификаторы родительских способностей для наследования.</summary>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialPassivePrototype>))]
    public string[]? Parents { get; private set; }
    /// <summary>Определяет, что прототип служит только шаблоном для наследования.</summary>
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    /// <summary>Разрешает проверять мёртвую цель, но не активирует школу умершего владельца.</summary>
    [DataField] public bool AllowDead;
    /// <summary>События, запускающие способность; заданный список заменяет унаследованный.</summary>
    [DataField] public MartialTrigger[] Trigger = [];
    /// <summary>Вероятность срабатывания от 0 до 1.</summary>
    [DataField] public float Chance = 1f;
    /// <summary>Время до следующего срабатывания, в секундах.</summary>
    [DataField] public float Cooldown;
    /// <summary>Запрещает способность при ограниченном знании боевого искусства.</summary>
    [DataField] public bool FullOnly;
    /// <summary>Определяет, применяется ли способность до или после основного действия.</summary>
    [DataField] public MartialPhase Phase;
    /// <summary>Условия срабатывания; заданный список заменяет унаследованный.</summary>
    [DataField] public EntityCondition[] Conditions = [];
    /// <summary>Эффекты способности; заданный список заменяет унаследованный.</summary>
    [DataField] public EntityEffect[] Effects = [];

    /// <summary>Проверяет поля, которые не зависят от других прототипов.</summary>
    public IEnumerable<string> Validate()
    {
        if (Trigger.Length == 0 || Trigger.Distinct().Count() != Trigger.Length)
            yield return $"{ID}.Trigger must be nonempty and unique";
        if (Effects.Length == 0)
            yield return $"{ID}.Effects cannot be empty";
        if (!Enum.IsDefined(Phase))
            yield return $"{ID}.Phase = {Phase}";
        foreach (var trigger in Trigger)
        {
            if (trigger is not (MartialTrigger.UnarmedHit or MartialTrigger.WeaponHit or MartialTrigger.IncomingAttack)
                && !(Phase == MartialPhase.After && trigger is MartialTrigger.Miss))
                yield return $"{ID}.Trigger = {trigger} unsupported in Phase {Phase}";
        }
        if (Chance is not (>= 0 and <= 1))
            yield return $"{ID}.Chance = {Chance}";
        if (!MartialMovePrototype.ValidTime(Cooldown) || Cooldown > 0 && TimeSpan.FromSeconds(Cooldown) == TimeSpan.Zero)
            yield return $"{ID}.Cooldown = {Cooldown}";
    }
}
