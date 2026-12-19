using Content.Client.Gameplay;
using Content.Client.Guidebook;
using Content.Shared.Guidebook;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Robust.Client.Player;
using Robust.Client.State;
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

    private EntityUid? _body;
    private readonly HashSet<EntityUid> _shownRoles = new();
    private readonly HashSet<EntityUid> _currentRoles = new();

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // Роли, разум и управляемое тело могут прийти в разных сетевых состояниях.
        // Окно руководства готово только после перехода в игровое состояние.
        if (_state.CurrentState is not GameplayState || _player.LocalSession is not { } session)
        {
            _body = null;
            _shownRoles.Clear();
            return;
        }

        // Временное посещение призрака или задержка привязки тела не являются выдачей новой роли.
        if (_player.LocalEntity is not { } body ||
            !_minds.TryGetMind(session.UserId, out _, out var mind) || mind.OwnedEntity != body)
            return;

        if (_body != body)
        {
            _body = body;
            _shownRoles.Clear();
        }

        _currentRoles.Clear();
        List<ProtoId<GuideEntryPrototype>>? guides = null;
        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (!_roleQuery.TryComp(role, out var roleComp) ||
                !_prototypes.TryIndex(roleComp.AntagPrototype, out var antag) ||
                !antag.OpenGuidebookOnRoleAcquisition || antag.Guides is not { Count: > 0 } entries)
                continue;

            _currentRoles.Add(role);
            if (!_shownRoles.Add(role))
                continue;

            guides ??= new List<ProtoId<GuideEntryPrototype>>();
            foreach (var entry in entries)
            {
                if (!guides.Contains(entry))
                    guides.Add(entry);
            }
        }

        // Повторная выдача снятой роли должна снова показать её руководство.
        _shownRoles.IntersectWith(_currentRoles);
        if (guides != null)
            _guidebook.OpenHelp(guides);
    }
}
