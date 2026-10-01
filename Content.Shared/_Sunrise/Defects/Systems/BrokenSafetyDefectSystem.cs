using Content.Shared.Defects.Components;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared.Defects.Systems;

/// <summary>
/// Имитация сломанного предохранителя: после выстрела режим оружия иногда меняется.
/// </summary>
public sealed partial class BrokenSafetyDefectSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedGunSystem _gunSystem = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DefectSystem _defectSystem = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BrokenSafetyDefectComponent, GunShotEvent>(OnGunShot);
    }

    private void OnGunShot(Entity<BrokenSafetyDefectComponent> ent, ref GunShotEvent args)
    {
        // Результат выбирается сервером и приходит клиентам вместе с GunComponent.
        var chance = Math.Clamp(ent.Comp.ModeChangeChance * _defectSystem.GetDefectSeverityMultiplier(ent.Owner), 0f, 1f);
        if (_net.IsClient || !_random.Prob(chance))
            return;

        if (!_gunSystem.TryRandomizeFireMode(ent.Owner))
            return;

        _popup.PopupEntity(Loc.GetString("gun-broken-safety"), ent.Owner, args.User, PopupType.SmallCaution);
    }
}
