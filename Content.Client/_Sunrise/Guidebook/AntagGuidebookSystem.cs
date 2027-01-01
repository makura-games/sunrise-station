using Content.Client.Gameplay;
using Content.Client.Guidebook;
using Content.Shared.Guidebook;
using Content.Shared.Mind;
using Content.Shared.Roles.Components;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Guidebook;

/// <summary>
/// Открывает назначенное в прототипе антагониста руководство для новых ролей и тел локального игрока.
/// </summary>
public sealed partial class AntagGuidebookSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private GuidebookSystem _guidebook = default!;
    [Dependency] private EntityQuery<MindRoleComponent> _roleQuery = default!;

    private readonly HashSet<EntityUid> _shownRoles = new();
    private EntityUid? _body;
    private bool _pending;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => _pending = true);
        SubscribeLocalEvent<MindComponent, EntInsertedIntoContainerMessage>(OnRoleInserted);
        SubscribeLocalEvent<MindComponent, EntRemovedFromContainerMessage>(OnRoleRemoved);
        _state.OnStateChanged += OnStateChanged;
    }

    public override void Shutdown()
    {
        _state.OnStateChanged -= OnStateChanged;
        base.Shutdown();
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        _pending = args.NewState is GameplayState;
        _body = null;
        _shownRoles.Clear();
    }

    private void OnRoleInserted(Entity<MindComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == MindComponent.MindRoleContainerId)
            _pending = true;
    }

    private void OnRoleRemoved(Entity<MindComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == MindComponent.MindRoleContainerId)
            _shownRoles.Remove(args.Entity);
    }

    public override void FrameUpdate(float frameTime)
    {
        // Дожидаемся применения сетевого состояния и создания окна игрового экрана.
        if (!_pending)
            return;

        if (_state.CurrentState is not GameplayState ||
            _player.LocalSession is not { } session ||
            _player.LocalEntity is not { } body)
        {
            _pending = false;
            return;
        }

        // Привязка игрока может прийти раньше обновления разума.
        if (!_minds.TryGetMind(session.UserId, out _, out var mind) || mind.CurrentEntity != body)
            return;

        _pending = false;
        if (mind.OwnedEntity != body)
            return;

        if (_body != body)
        {
            _body = body;
            _shownRoles.Clear();
        }

        List<ProtoId<GuideEntryPrototype>>? guides = null;
        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (_shownRoles.Contains(role) ||
                !_roleQuery.TryComp(role, out var roleComp) ||
                !_prototypes.TryIndex(roleComp.AntagPrototype, out var antag) ||
                !antag.OpenGuidebookOnRoleAcquisition || antag.Guides is not { Count: > 0 } entries)
                continue;

            _shownRoles.Add(role);
            guides ??= new List<ProtoId<GuideEntryPrototype>>();
            foreach (var entry in entries)
            {
                if (!guides.Contains(entry))
                    guides.Add(entry);
            }
        }

        if (guides != null)
            _guidebook.OpenHelp(guides);
    }
}
