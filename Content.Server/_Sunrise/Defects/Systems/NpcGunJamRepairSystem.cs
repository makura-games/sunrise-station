using Content.Server.NPC.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.Defects.Systems;

/// <summary>
/// Позволяет NPC самостоятельно устранять клин оружия после короткой задержки.
/// </summary>
public sealed partial class NpcGunJamRepairSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private GunJamSystem _gunJam = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _repairAt = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GunJamDefectComponent, ComponentShutdown>(OnJamShutdown);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<GunJamDefectComponent, TransformComponent>();
        while (query.MoveNext(out var gun, out var jam, out var xform))
        {
            EntityUid? user = null;

            if (_npc.IsNpc(gun))
            {
                user = gun;
            }
            else if (_container.TryGetOuterContainer(gun, xform, out var container) && _npc.IsNpc(container.Owner))
            {
                user = container.Owner;
            }

            if (!jam.IsJammed || user == null)
            {
                _repairAt.Remove(gun);
                continue;
            }

            if (!_repairAt.TryGetValue(gun, out var repairAt))
            {
                _repairAt[gun] = _timing.CurTime + jam.ClearJamDelay;
                continue;
            }

            if (_timing.CurTime < repairAt)
                continue;

            _gunJam.TryClearJam(gun, user.Value);
            _repairAt.Remove(gun);
        }
    }

    private void OnJamShutdown(EntityUid uid, GunJamDefectComponent component, ComponentShutdown args)
    {
        _repairAt.Remove(uid);
    }
}
