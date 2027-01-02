using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Маркер сущности-галлюцинации, видимой только одному игроку и не способной наносить реальный урон.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class HallucinationEntityComponent : Component
{
    /// <summary>
    /// Время следующего звука шага для бегущего фантома.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan NextFootstepTime;

    /// <summary>
    /// Является ли фантом стремительным бегуном, который исчезает при контакте с игроком.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsRusher;

    /// <summary>
    /// Является ли фантом чёрным силуэтом, преследующим игрока и вводящим его в стамина-крит при касании.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsShadowStalker;

    /// <summary>
    /// Единственный игрок, который видит эту галлюцинацию.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid Viewer;

    /// <summary>
    /// Время автоматического исчезновения фантома.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan DespawnTime;

    /// <summary>
    /// Исчезать ли при получении удара от игрока.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool DespawnOnHit = true;

    /// <summary>
    /// Является ли сущность двойником-самоубийцей, ожидающим обнаружения игроком.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsSuicideClone;

    /// <summary>
    /// Обнаружил ли уже игрок двойника-самоубийцу.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool SuicideTriggered;

    /// <summary>
    /// Исчезать ли при взаимодействии рукой (осмотр/обыск).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool DespawnOnInteract = true;

    /// <summary>
    /// Время срабатывания выстрела при фейковом самоубийстве (если не равно TimeSpan.Zero).
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan SuicideShotTime;

    /// <summary>
    /// Совершил ли уже двойник выстрел.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool HasShot;

    /// <summary>
    /// Является ли фантом ведущим культистом, медленно приближающимся к спящему игроку.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsCultistApproacher;
}
