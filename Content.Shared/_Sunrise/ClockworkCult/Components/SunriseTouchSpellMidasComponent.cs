using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Активное касание Мидаса для преобразования металлов, латуни и силиконов.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SunriseTouchSpellMidasComponent : Component
{
    /// <summary>
    /// Тип стопки обычного металла, превращаемого в латунь по <see cref="MetalToBrassRatio"/>.
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype> MetalStackType = "Steel";

    /// <summary>
    /// Число единиц стали на лист латуни (Paradise <c>CLOCK_METAL_TO_BRASS</c>).
    /// </summary>
    [DataField]
    public int MetalToBrassRatio = 5;

    /// <summary>
    /// Тип стопки пластали, превращаемой в латунь в отношении 1:1.
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype> PlasteelStackType = "Plasteel";

    /// <summary>
    /// Тип стопки латуни, открывающей радиальный выбор плиты или шестерни интеграции.
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype> BrassStackType = "Brass";

    /// <summary>
    /// Прототип латуни при превращении стали или пластали.
    /// </summary>
    [DataField]
    public EntProtoId SheetBrassPrototype = "SheetBrass1";

    /// <summary>
    /// Прототип плиты при превращении латуни.
    /// </summary>
    [DataField]
    public EntProtoId ClockSlabPrototype = "SunriseClockworkSlab";

    /// <summary>
    /// Прототип шестерни интеграции при превращении латуни.
    /// </summary>
    [DataField]
    public EntProtoId IntegrationCogPrototype = "SunriseIntegrationCog";

    /// <summary>
    /// Звук успешного преобразования или обращения касанием Мидаса.
    /// </summary>
    [DataField]
    public SoundSpecifier? CastSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/cult_spell.ogg");

    /// <summary>
    /// Фраза шёпота при успешном касании Мидаса (как в <c>clock_magic.dm</c>).
    /// </summary>
    [DataField]
    public LocId CastWhisperPhrase = "clockwork-midas-whisper";

    /// <summary>
    /// Прототип оболочки марадёра при превращении пустого или мёртвого ядра ИИ.
    /// </summary>
    [DataField]
    public EntProtoId MarauderShellPrototype = "SunriseMarauderShell";

    /// <summary>
    /// Прототип искр при подготовке касания Мидаса на силиконе.
    /// </summary>
    [DataField]
    public EntProtoId SparksPrototype = "EffectSparks";

    /// <summary>
    /// Звук начала подготовки касания Мидаса на силиконе.
    /// </summary>
    [DataField]
    public SoundSpecifier SiliconStartSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/airlockforced.ogg");

    /// <summary>
    /// Длительность DoAfter обращения живого борга или станционного ИИ.
    /// </summary>
    [DataField]
    public TimeSpan SiliconConvertDelay = TimeSpan.FromSeconds(9);

    /// <summary>
    /// Длительность оглушения борга после обращения касанием Мидаса.
    /// </summary>
    [DataField]
    public TimeSpan BorgStunDuration = TimeSpan.FromSeconds(6);

    /// <summary>
    /// Стопка латуни, ожидающая выбора в меню; расходуется только после подтверждения.
    /// </summary>
    [ViewVariables]
    public EntityUid? PendingBrassTarget;

    /// <summary>
    /// Действие, создавшее ауру; удаляется при фактическом расходовании заклинания.
    /// </summary>
    [ViewVariables]
    public EntityUid? SourceAction;
}

/// <summary>
/// Событие успешного касания Мидаса для серверного шёпота заклинания.
/// </summary>
[ByRefEvent]
public readonly record struct ClockworkMidasAppliedEvent(EntityUid User, string Phrase);
