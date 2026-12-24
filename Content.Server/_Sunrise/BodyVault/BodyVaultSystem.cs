using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Managers;
using Content.Shared._Sunrise.Movement.Carrying;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.BodyVault;

/// <summary>
/// Прячет тела в хранилища, останавливает для них время и возвращает их при любой гибели хранилища.
/// </summary>
public sealed partial class BodyVaultSystem : EntitySystem
{
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<ActiveCanBeCarriedComponent> _carriedQuery = default!;
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;
    [Dependency] private EntityQuery<BodyComponent> _bodyQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BodyVaultComponent, ComponentInit>(OnVaultInit);
        SubscribeLocalEvent<BodyVaultComponent, MobStateChangedEvent>(OnVaultStateChanged);
        SubscribeLocalEvent<BodyVaultComponent, EntityTerminatingEvent>(OnVaultTerminating);
        SubscribeLocalEvent<BodyVaultComponent, EntRemovedFromContainerMessage>(OnBodyRemoved);

        SubscribeLocalEvent<StoredBodyComponent, MobStateChangedEvent>(OnBodyStateChanged);
        SubscribeLocalEvent<StoredBodyComponent, EntityUnpausedEvent>(OnBodyUnpaused);
    }

    private void OnVaultInit(Entity<BodyVaultComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Bodies = _container.EnsureContainer<Container>(ent, BodyVaultComponent.ContainerId);
    }

    private void OnVaultStateChanged(Entity<BodyVaultComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            ReleaseAll(ent);
    }

    private void OnVaultTerminating(Entity<BodyVaultComponent> ent, ref EntityTerminatingEvent args)
    {
        ReleaseAll(ent);
    }

    private void OnBodyRemoved(Entity<BodyVaultComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != BodyVaultComponent.ContainerId || TerminatingOrDeleted(args.Entity))
            return;

        var paused = Paused(ent);
        foreach (var part in GetParts(args.Entity))
        {
            // Метка возвращает паузу, поэтому снимается первой.
            RemComp<StoredBodyComponent>(part);
            SetPaused(part, paused);
        }
    }

    private void OnBodyStateChanged(Entity<StoredBodyComponent> ent, ref MobStateChangedEvent args)
    {
        // Ожившему внутри делать нечего: время для него стоит, и сам он не выберется.
        if (args.NewMobState == MobState.Alive)
            _container.TryRemoveFromContainer(ent.Owner, force: true);
    }

    private void OnBodyUnpaused(Entity<StoredBodyComponent> ent, ref EntityUnpausedEvent args)
    {
        SetPaused(ent, true);
    }

    /// <summary>
    /// Осталось ли в хранилище место.
    /// </summary>
    public bool HasRoom(Entity<BodyVaultComponent> vault)
    {
        return vault.Comp.Capacity is not { } capacity || vault.Comp.Bodies.Count < capacity;
    }

    /// <summary>
    /// Возьмёт ли хранилище это тело. Подходят гуманоиды без сознания и мёртвые, если они не спрятаны в шкафу
    /// или в другом хранилище и никто не держит их на руках. Расстояние не проверяется.
    /// </summary>
    public bool CanStore(Entity<BodyVaultComponent> vault, EntityUid body)
    {
        return !TerminatingOrDeleted(vault) &&
               !TerminatingOrDeleted(body) &&
               !_mobState.IsDead(vault) &&
               HasRoom(vault) &&
               _humanoidQuery.HasComp(body) &&
               _mobState.IsIncapacitated(body) &&
               // Переноска тут же вытащила бы тело обратно.
               !_carriedQuery.HasComp(body) &&
               !_container.IsEntityInContainer(body);
    }

    /// <summary>
    /// Прячет тело в хранилище. Внутри оно не истекает кровью, не гниёт и не горит.
    /// </summary>
    public bool TryStore(Entity<BodyVaultComponent> vault, EntityUid body)
    {
        if (!CanStore(vault, body) || !_container.Insert(body, vault.Comp.Bodies))
            return false;

        _flammable.TryExtinguish(body);

        foreach (var part in GetParts(body))
        {
            EnsureComp<StoredBodyComponent>(part);
            SetPaused(part, true);
        }

        if (_actorQuery.TryComp(body, out var actor))
        {
            _chatManager.DispatchServerMessage(actor.PlayerSession,
                Loc.GetString("sunrise-body-vault-stored", ("vault", vault.Owner)));
        }

        return true;
    }

    /// <summary>
    /// Возвращает наружу все тела в том же состоянии, в каком они попали внутрь.
    /// </summary>
    public void ReleaseAll(Entity<BodyVaultComponent> vault)
    {
        // Сразу на землю: шкаф, в котором лежит само хранилище, могут удалять вместе с ним.
        var destination = _transform.GetMoverCoordinates(vault);

        // Вместе с сеткой или картой исчезает всё, что на ней стоит.
        if (TerminatingOrDeleted(destination.EntityId))
            return;

        _container.EmptyContainer(vault.Comp.Bodies, force: true, destination: destination);
    }

    /// <summary>
    /// Части, для которых в хранилище стоит время: само тело и его органы.
    /// Одежда живёт как обычно, поэтому датчики костюма всё ещё показывают, где искать тело.
    /// </summary>
    private IEnumerable<EntityUid> GetParts(EntityUid body)
    {
        yield return body;

        if (!_bodyQuery.TryComp(body, out var comp) || comp.Organs is not { } organs)
            yield break;

        foreach (var organ in organs.ContainedEntities)
        {
            yield return organ;
        }
    }
}
