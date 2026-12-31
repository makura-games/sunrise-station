using System.Linq;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

public enum MartialPassiveMode : byte { Reactive, State }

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

    /// <summary>Реакция на действие или поддерживаемое состояние владельца.</summary>
    [DataField] public MartialPassiveMode Mode;
    /// <summary>Модификаторы состояния без срока действия.</summary>
    [DataField] public ProtoId<MartialModifierPrototype>[] Modifiers = [];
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
    [DataField] public MartialCondition[] Conditions = [];
    /// <summary>Эффекты способности; заданный список заменяет унаследованный.</summary>
    [DataField] public MartialEffect[] Effects = [];

    /// <summary>Проверяет режим и поля, которые не зависят от других прототипов.</summary>
    public IEnumerable<string> Validate()
    {
        if (Mode == MartialPassiveMode.State)
        {
            if (Modifiers.Length == 0 || Modifiers.Distinct().Count() != Modifiers.Length)
                yield return $"{ID}.Modifiers must be nonempty and unique";
            if (Trigger.Length != 0 || Effects.Length != 0 || Chance != 1 || Cooldown != 0
                || Phase != MartialPhase.After || AllowDead)
                yield return $"{ID}.Mode State forbids Trigger, Effects, Chance, Cooldown, Before and AllowDead";
            yield break;
        }

        if (Mode != MartialPassiveMode.Reactive || Modifiers.Length != 0)
            yield return $"{ID}.Mode = {Mode} incompatible with Modifiers";
        if (Trigger.Length == 0 || Trigger.Distinct().Count() != Trigger.Length)
            yield return $"{ID}.Trigger must be nonempty and unique";
        if (Effects.Length == 0)
            yield return $"{ID}.Effects cannot be empty";
        if (!Enum.IsDefined(Phase))
            yield return $"{ID}.Phase = {Phase}";
        foreach (var trigger in Trigger)
        {
            if (trigger is not (MartialTrigger.UnarmedHit or MartialTrigger.WeaponHit or MartialTrigger.IncomingAttack)
                && !(Phase == MartialPhase.After && trigger is MartialTrigger.Miss or MartialTrigger.Movement or MartialTrigger.Stationary))
                yield return $"{ID}.Trigger = {trigger} unsupported in Phase {Phase}";
        }
        if (Chance is not (>= 0 and <= 1))
            yield return $"{ID}.Chance = {Chance}";
        if (!MartialMovePrototype.ValidTime(Cooldown) || Cooldown > 0 && TimeSpan.FromSeconds(Cooldown) == TimeSpan.Zero)
            yield return $"{ID}.Cooldown = {Cooldown}";
    }
}
