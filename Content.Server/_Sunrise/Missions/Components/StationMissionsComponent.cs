using Content.Shared._Sunrise.Missions;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Missions.Components;

/// <summary>
/// Доска миссий станции. Без планеты под станцией ничего не делает.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(StationMissionSystem))]
public sealed partial class StationMissionsComponent : Component
{
    /// <summary>
    /// Миссии, из которых составляются предложения.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<StationMissionPrototype>> Missions = new();

    /// <summary>
    /// Сколько предложений висит на доске одновременно.
    /// </summary>
    [DataField]
    public int OfferCount = 3;

    /// <summary>
    /// Перерыв после выполненной или проваленной миссии.
    /// </summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(8);

    /// <summary>
    /// Сколько проходит между появлением двух предложений. Поиск мест для целей не бесплатный.
    /// </summary>
    [DataField]
    public TimeSpan OfferInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Через сколько предложение, которое никто не взял, уступает место другому.
    /// Пока доска у кого-нибудь открыта, предложения не меняются.
    /// </summary>
    [DataField]
    public TimeSpan OfferLifetime = TimeSpan.FromMinutes(15);

    /// <summary>
    /// За сколько до опасной погоды перестают появляться новые предложения.
    /// </summary>
    [DataField]
    public TimeSpan StormMargin = TimeSpan.FromMinutes(1);

    /// <summary>
    /// За сколько до прибытия эвакуационного шаттла доска закрывается.
    /// </summary>
    [DataField]
    public TimeSpan EvacuationMargin = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Цвет меток на картах станции и сообщений о миссиях.
    /// </summary>
    [DataField]
    public Color Color = Color.FromHex("#F2B632");

    /// <summary>
    /// Звук сообщений о миссиях.
    /// </summary>
    [DataField]
    public SoundSpecifier? AnnouncementSound = new SoundPathSpecifier("/Audio/Misc/notice1.ogg");

    /// <summary>
    /// Предложения на доске.
    /// </summary>
    [ViewVariables]
    public readonly List<StationMissionOffer> Offers = new();

    /// <summary>
    /// Сообщила ли консоль о предложениях, которые появились после прошлой миссии.
    /// </summary>
    [ViewVariables]
    public bool OffersAnnounced;

    /// <summary>
    /// Сколько раз каждую миссию выполнили в этом раунде.
    /// </summary>
    [ViewVariables]
    public readonly Dictionary<ProtoId<StationMissionPrototype>, int> Completions = new();

    /// <summary>
    /// Состояние доски, которое видели игроки в последний раз.
    /// </summary>
    [ViewVariables]
    public StationMissionBoardStatus Status = StationMissionBoardStatus.NoPlanet;

    /// <summary>
    /// Когда закончится перерыв после прошлой миссии.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan CooldownEnd;

    /// <summary>
    /// Когда можно искать место для следующего предложения.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextOffer;

    /// <summary>
    /// Когда система снова займётся этой станцией.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}

/// <summary>
/// Предложение на доске. Места целей известны заранее, чтобы показать расстояние и направление.
/// </summary>
/// <param name="Mission">Миссия.</param>
/// <param name="Sites">Места, которые займут цели.</param>
/// <param name="ExpireTime">Когда предложение можно заменить другим.</param>
public sealed record StationMissionOffer(
    ProtoId<StationMissionPrototype> Mission,
    List<StationMissionSite> Sites,
    TimeSpan ExpireTime);

/// <param name="Entry">Какая цель здесь встанет.</param>
/// <param name="Tile">Середина места в координатах сетки планеты.</param>
/// <param name="Info">То же место для доски: расстояние и направление от станции.</param>
public readonly record struct StationMissionSite(
    StationMissionTargetEntry Entry,
    Vector2i Tile,
    StationMissionSiteInfo Info);
