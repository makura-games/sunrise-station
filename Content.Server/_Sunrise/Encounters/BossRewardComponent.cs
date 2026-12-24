using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Награда за победу над боссом с <see cref="BossEncounterComponent"/>. Выдаётся один раз
/// и только если босса убили игроки: удалённый или умерший без них не оставляет ничего.
/// </summary>
[RegisterComponent, Access(typeof(BossRewardSystem))]
public sealed partial class BossRewardComponent : Component
{
    /// <summary>
    /// Сколько тикетов получает каждый участник боя.
    /// </summary>
    [DataField]
    public int Tickets;

    /// <summary>
    /// Добыча, одна на всех участников.
    /// </summary>
    [DataField]
    public EntityTableSelector? Loot;

    /// <summary>
    /// Сундук, один на каждых <see cref="ParticipantsPerChest"/> участников.
    /// </summary>
    [DataField]
    public EntProtoId? Chest;

    /// <summary>
    /// На скольких участников приходится один сундук. Неполной группе сундук тоже положен.
    /// </summary>
    [DataField]
    public int ParticipantsPerChest = 2;

    /// <summary>
    /// Объявление для всей карты, когда на ней впервые побеждён такой босс.
    /// </summary>
    [DataField]
    public LocId? Announcement;

    /// <summary>
    /// Звук объявления.
    /// </summary>
    [DataField]
    public SoundSpecifier? AnnouncementSound;
}
