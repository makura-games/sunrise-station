using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Effects;

/// <summary>Дополнительный урон и контроль. Условия проверяются по снимку последнего действия.</summary>
public sealed partial class MartialImpact : EntityEffectBase<MartialImpact>
{
    /// <summary>Ограничивает эффект позой противника до удара.</summary>
    [DataField] public bool? Down;
    /// <summary>Различает удар кулаком и удар надетой перчаткой.</summary>
    [DataField] public bool? Gloved;
    /// <summary>Дополнительный тупой урон.</summary>
    [DataField] public float Blunt;
    /// <summary>Дополнительный режущий урон.</summary>
    [DataField] public float Slash;
    /// <summary>Прирост режущего урона за каждое повторение серии.</summary>
    [DataField] public float Increment;
    /// <summary>Урон выносливости цели.</summary>
    [DataField] public float Stamina;
    /// <summary>Восстановление выносливости исполнителя.</summary>
    [DataField] public float Recover;
    /// <summary>Время опрокидывания в секундах.</summary>
    [DataField] public float Knockdown;
    /// <summary>Выбивать предметы при падении.</summary>
    [DataField] public bool Drop = true;
    /// <summary>Оглушение в секундах.</summary>
    [DataField] public float Stun;
    /// <summary>Ограничить оглушение оставшимся временем опрокидывания.</summary>
    [DataField] public bool LimitToKnockdown;
    /// <summary>Повышать уязвимость к ближнему бою на время опрокидывания.</summary>
    [DataField] public bool Expose;
    /// <summary>Время ускорения атак исполнителя в секундах.</summary>
    [DataField] public float Haste;
    /// <summary>Паралич в секундах.</summary>
    [DataField] public float Paralyze;
    /// <summary>Длительность сна уже истощённой цели в секундах.</summary>
    [DataField] public float SleepExhausted;
    /// <summary>Масштабировать урон и опрокидывание по скорости движения.</summary>
    [DataField] public bool ScaleBySpeed;
    /// <summary>Умножать урон на накопленную силу.</summary>
    [DataField] public bool ScaleByPower;
    /// <summary>Удваивать дополнительный урон при внезапном нападении.</summary>
    [DataField] public bool DoubleOnSurprise;
    /// <summary>Вместо фиксированного урона нанести порог смерти без сопротивлений.</summary>
    [DataField] public bool Lethal;
    /// <summary>Различать одиночный удар и взмах, кулак и режущее оружие.</summary>
    [DataField] public bool Ambush;
}

/// <summary>Перемещение бойцов и предметов после подтверждения серии.</summary>
public sealed partial class MartialManeuver : EntityEffectBase<MartialManeuver>
{
    /// <summary>Выбить предмет из активной руки цели.</summary>
    [DataField] public bool Disarm;
    /// <summary>Попытаться подобрать выбитый предмет.</summary>
    [DataField] public bool Take;
    /// <summary>Дальность отбрасывания в тайлах.</summary>
    [DataField] public float Distance;
    /// <summary>Скорость отбрасывания в тайлах в секунду.</summary>
    [DataField] public float Speed = 7;
    /// <summary>Масштабировать дальность по скорости движения.</summary>
    [DataField] public bool ScaleBySpeed;
    /// <summary>Снять опрокидывание у исполнителя.</summary>
    [DataField] public bool Stand;
    /// <summary>Сопроводить удар сальто.</summary>
    [DataField] public bool Flip;
    /// <summary>Коэффициент оставшейся задержки атаки.</summary>
    [DataField] public float NextAttack = 1;
}

/// <summary>Временное изменение скорости с отдельной группой обновления.</summary>
public sealed partial class MartialSlow : EntityEffectBase<MartialSlow>
{
    /// <summary>Прототип замедления.</summary>
    [DataField(required: true)] public EntProtoId Status;
    /// <summary>Длительность в секундах.</summary>
    [DataField(required: true)] public float Duration;
    /// <summary>Доля исходной скорости.</summary>
    [DataField] public float Factor = 1;
    /// <summary>Умножить время и разделить скорость на силу приёма.</summary>
    [DataField] public bool ScaleBySpeed;
    /// <summary>При атаке сзади продлить замедление и немоту в полтора раза.</summary>
    [DataField] public float Silence;
}
