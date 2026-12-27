using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Маркер серверной сущности-галлюцинации, видимой только одному игроку и не способной наносить реальный урон.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class HallucinationEntityComponent : Component
{
    /// <summary>
    /// Время следующего звука шага для бегущего фантома.
    /// </summary>
    [DataField]
    public TimeSpan NextFootstepTime;

    /// <summary>
    /// Является ли фантом стремительным бегуном, который исчезает при контакте с игроком.
    /// </summary>
    [DataField]
    public bool IsRusher;
    /// <summary>
    /// Единственный игрок, который видит эту галлюцинацию.
    /// </summary>
    [DataField]
    public EntityUid Viewer;

    /// <summary>
    /// Время автоматического исчезновения фантома.
    /// </summary>
    [DataField]
    public TimeSpan DespawnTime;

    /// <summary>
    /// Исчезать ли при получении удара от игрока.
    /// </summary>
    [DataField]
    public bool DespawnOnHit = true;

    /// <summary>
    /// Является ли сущность двойником-самоубийцей, ожидающим обнаружения игроком.
    /// </summary>
    [DataField]
    public bool IsSuicideClone;

    /// <summary>
    /// Обнаружил ли уже игрок двойника-самоубийцу.
    /// </summary>
    [DataField]
    public bool SuicideTriggered;

    /// <summary>
    /// Исчезать ли при взаимодействии рукой (осмотр/обыск).
    /// </summary>
    [DataField]
    public bool DespawnOnInteract = true;
    /// <summary>
    /// Должен ли фантом преследовать и атаковать владельца.
    /// </summary>
    [DataField]
    public bool IsAttacker;

    /// <summary>
    /// Время следующего замаха/атаки фантома.
    /// </summary>
    [DataField]
    public TimeSpan NextAttackTime;
    /// <summary>
    /// Время срабатывания выстрела при фейковом самоубийстве (если не равно TimeSpan.Zero).
    /// </summary>
    [DataField]
    public TimeSpan SuicideShotTime;

    /// <summary>
    /// Совершил ли уже двойник выстрел.
    /// </summary>
    [DataField]
    public bool HasShot;
}
