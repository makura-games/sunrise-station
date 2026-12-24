using Content.Server._Sunrise.BodyVault;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.TribeNests;

/// <summary>
/// Гнездо племени. Прячет в <see cref="BodyVaultComponent"/> раненых и мёртвых, которых к нему принесли,
/// и откладывает за них яйца.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(TribeNestSystem))]
public sealed partial class TribeNestComponent : Component
{
    /// <summary>
    /// Что откладывает гнездо: роль для призрака, из которой вылупляется член племени.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Egg;

    /// <summary>
    /// Сколько тел гнездо берёт за одно яйцо.
    /// </summary>
    [DataField]
    public int BodiesPerEgg = 2;

    /// <summary>
    /// Сколько членов племени может жить одновременно.
    /// </summary>
    [DataField]
    public int MaxMembers = 6;

    /// <summary>
    /// Сколько игроков должно быть на сервере, чтобы яйца достались призракам.
    /// </summary>
    [DataField]
    public int MinPlayers = 25;

    /// <summary>
    /// Сколько проходит между двумя отложенными яйцами.
    /// </summary>
    [DataField]
    public TimeSpan EggInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Наименьшее расстояние от гнезда до нового яйца. Вплотную к гнезду остаётся место для тел.
    /// </summary>
    [DataField]
    public float MinEggRange = 1.5f;

    /// <summary>
    /// Как далеко от гнезда лежат его яйца. Ничьё яйцо, которое оказалось ближе, гнездо принимает как своё.
    /// </summary>
    [DataField]
    public float MaxEggRange = 2.4f;

    /// <summary>
    /// С какого расстояния гнездо дотягивается до тела.
    /// </summary>
    [DataField]
    public float TakeRange = 1.5f;

    /// <summary>
    /// Сколько времени остаётся, чтобы оттащить тело от гнезда.
    /// </summary>
    [DataField]
    public TimeSpan TakeDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Звук, с которым гнездо тянется к телу.
    /// </summary>
    [DataField]
    public SoundSpecifier? ReachSound;

    /// <summary>
    /// Звук, с которым гнездо забирает тело.
    /// </summary>
    [DataField]
    public SoundSpecifier? TakeSound;

    /// <summary>
    /// Звук, с которым появляется новое яйцо.
    /// </summary>
    [DataField]
    public SoundSpecifier? EggSound;

    /// <summary>
    /// Яйца, из которых ещё никто не вылупился.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Eggs = new();

    /// <summary>
    /// Сколько тел гнездо уже забрало, но ещё не обменяло на яйца.
    /// </summary>
    [ViewVariables]
    public int Offering;

    /// <summary>
    /// К какому телу гнездо сейчас тянется.
    /// </summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>
    /// Когда гнездо заберёт это тело.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan TakeTime;

    /// <summary>
    /// Раньше этого времени новое яйцо не появится.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEgg;

    /// <summary>
    /// Когда гнездо в следующий раз осмотрится вокруг.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}
