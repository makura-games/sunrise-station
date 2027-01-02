using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Components;

[RegisterComponent]
public sealed partial class MartialRuntimeComponent : Component
{
    /// <summary>Неизрасходованные шаги активной школы в порядке ввода.</summary>
    public readonly List<MartialActionContext> History = new();

    /// <summary>Школа сохранённой серии на время недоступности персонажа.</summary>
    public ProtoId<MartialArtPrototype>? SuspendedStyle;

    /// <summary>Откаты принадлежат телу и сохраняются при смене школы.</summary>
    public readonly Dictionary<ProtoId<MartialMovePrototype>, TimeSpan> Cooldowns = new();

    /// <summary>Откаты реакций активной школы.</summary>
    public readonly Dictionary<ProtoId<MartialPassivePrototype>, TimeSpan> PassiveCooldowns = new();

    /// <summary>Следующее доступное время внезапной атаки.</summary>
    public TimeSpan SurpriseReady;
    /// <summary>Последний безоружный удар для нарастающего урона.</summary>
    public TimeSpan LastStrike;
    /// <summary>Успешные повторения нарастающего приёма за непрерывную серию.</summary>
    public int Repetitions;
    /// <summary>Начало неподвижной стойки.</summary>
    public TimeSpan StillSince;
    /// <summary>Конец и уровень усиления следующего удара дракона.</summary>
    public TimeSpan PowerEnds;
    /// <summary>Множитель урона приёма от накопленных блоков.</summary>
    public float Power = 1f;

    /// <summary>Готовность внезапной атаки на первом шаге выполняемого приёма.</summary>
    public bool SurpriseOpener;

    /// <summary>Защищает от повторного запуска эффектов из вложенных событий.</summary>
    public bool Executing;
}
