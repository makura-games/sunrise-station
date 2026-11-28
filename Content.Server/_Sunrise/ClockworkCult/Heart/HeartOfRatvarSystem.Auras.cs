using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    [Dependency] private ClockworkAuraSystem _aura = default!;
    [Dependency] private ClockworkPowerPulseSystem _powerPulse = default!;

    private void HealCultistsInRange(EntityCoordinates center, float radius, DamageSpecifier damage, bool healAnimals = false)
    {
        _aura.CollectTargets(center, radius, _lookupBuffer);
        foreach (var target in _lookupBuffer)
        {
            if (_aura.IsLivingCultist(target))
                _damageable.TryChangeDamage(target, damage, true);

            if (healAnimals && _clockworkAnimalQuery.HasComponent(target) &&
                (!_mobStateQuery.TryGetComponent(target, out var state) || !_mobState.IsDead(target, state)))
            {
                _damageable.TryChangeDamage(target, damage, true);
            }
        }
    }

    private bool IsProtectedFromHeartEnchant(EntityUid target)
    {
        return _cultistQuery.HasComponent(target) || _bibleUserQuery.HasComponent(target);
    }
}
