using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Effects;

public sealed partial class MartialBranch : MartialEffect
{
    /// <summary>Дополнительный флаг текущего плана; без имени проверяются только Conditions.</summary>
    [DataField] public string? Flag;
    /// <summary>Эффекты при выполнении условий и наличии указанного флага.</summary>
    [DataField] public MartialEffect[] Then = [];
    /// <summary>Эффекты при невыполнении условий.</summary>
    [DataField] public MartialEffect[] Else = [];
}

public sealed partial class MartialSetFlag : MartialEffect
{
    /// <summary>Имя флага внутри одного исполнения; флаги не сохраняются на персонаже.</summary>
    [DataField(required: true)] public string Flag = default!;
    /// <summary>Установить или снять флаг.</summary>
    [DataField] public bool Value = true;
}

public sealed partial class MartialAddCounter : MartialEffect
{
    /// <summary>Имя изменяемого счётчика.</summary>
    [DataField(required: true)] public string Counter = default!;
    /// <summary>Прибавляемое значение; допускает отрицательные числа.</summary>
    [DataField(required: true)] public MartialValue Amount = default!;
    /// <summary>Счётчик участника либо направленной пары.</summary>
    [DataField] public MartialScope Scope;
}

public sealed partial class MartialResetCounter : MartialEffect
{
    /// <summary>Имя удаляемого счётчика.</summary>
    [DataField(required: true)] public string Counter = default!;
    /// <summary>Счётчик участника либо направленной пары.</summary>
    [DataField] public MartialScope Scope;
}

public sealed partial class MartialPlaySound : MartialEffect
{
    /// <summary>Звук для участников в области видимости.</summary>
    [DataField(required: true)] public SoundSpecifier Sound = default!;
}

public sealed partial class MartialPopup : MartialEffect
{
    /// <summary>Сообщение наблюдателям с аргументами user и target.</summary>
    [DataField(required: true)] public LocId Message;
}

public sealed partial class MartialEmote : MartialEffect
{
    /// <summary>Штатная эмоция с проверкой возможности её воспроизведения.</summary>
    [DataField(required: true)] public ProtoId<EmotePrototype> Emote;
}
