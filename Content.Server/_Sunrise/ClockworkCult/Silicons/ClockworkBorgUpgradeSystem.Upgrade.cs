using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server._Sunrise.ClockworkCult.Silicons;

public sealed partial class ClockworkBorgUpgradeSystem
{
    #region Borg Upgrade

    public bool TryUpgradeBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used)
    {
        if (!CanUpgradeBorg(borg, user, used))
            return false;

        return DoUpgradeBorg(borg, user, used);
    }

    public bool CanUpgradeBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!_upgradeQuery.HasComp(used))
            return false;

        if (borg.Owner == user || _scarabQuery.HasComp(borg.Owner))
            return false;

        if (_wiresPanelQuery.TryGetComponent(borg.Owner, out var panel) && !panel.Open)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("borg-panel-not-open"), borg.Owner, user);
            return false;
        }

        if (_mobState.IsDead(borg.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-borg-upgrade-dead"), borg.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (!_cultistQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-borg-upgrade-not-cultist"), borg.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (_clockBorgQuery.HasComp(borg.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-borg-already-upgraded"), borg.Owner, user, PopupType.Medium);
            return false;
        }

        return true;
    }

    private bool DoUpgradeBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used)
    {
        if (!_upgradeQuery.TryGetComponent(used, out var upgradeComp))
            return false;

        var firstConversion = !_cultistQuery.HasComp(borg.Owner);
        var preset = _serialization.CreateCopy(upgradeComp.Preset, notNullableOverride: true);
        if (!ConvertBorgFull(borg, preset))
            return false;

        if (firstConversion && _mind.TryGetMind(borg.Owner, out var mind, out _))
            _cultist.RewardConversion(mind);

        QueueDel(used);

        var borgUid = borg.Owner;

        // Сначала закрываем техпанель, затем запираем замок (LockedWiresPanel блокирует изменение панели при закрытом замке).
        if (_wiresPanelQuery.TryGetComponent(borgUid, out var panel) && panel.Open)
            _wires.TogglePanel(borgUid, panel, false, user);

        if (_lockQuery.TryGetComponent(borgUid, out var lockComp) && !lockComp.Locked)
            _lock.Lock(borgUid, null, lockComp);

        _audio.PlayPvs(preset.UpgradeSound, borgUid);
        _popup.PopupEntity(Loc.GetString("clockwork-borg-upgraded"), borgUid, PopupType.Large);
        return true;
    }

    #endregion

    #region Slab Panel Toggle

    public bool TryToggleBorgPanelLock(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used)
    {
        if (!CanToggleBorgPanelLock(borg, user, used))
            return false;

        DoToggleBorgPanelLock(borg, user);
        return true;
    }

    public bool CanToggleBorgPanelLock(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!_slabQuery.HasComp(used))
            return false;

        if (_activeEnchantQuery.HasComp(used)
            || (_enchantableQuery.TryGetComponent(used, out var enchantable) && enchantable.AppliedEnchant != null))
        {
            return false;
        }

        if (_disguise.IsDisguised(used))
            return false;

        if (borg.Owner == user || _scarabQuery.HasComp(borg.Owner))
            return false;

        if (!_cultistQuery.HasComp(user) || !_cultistQuery.HasComp(borg.Owner))
            return false;

        return _lockQuery.HasComp(borg.Owner);
    }

    private void DoToggleBorgPanelLock(Entity<BorgChassisComponent> borg, EntityUid user)
    {
        if (!_lockQuery.TryGetComponent(borg.Owner, out var lockComp))
            return;

        if (lockComp.Locked)
        {
            _lock.Unlock(borg.Owner, null, lockComp);
            _popup.PopupEntity(
                Loc.GetString("clockwork-borg-panel-unlocked", ("target", Identity.Entity(borg.Owner, EntityManager))),
                borg.Owner,
                user);
        }
        else
        {
            if (_wiresPanelQuery.TryGetComponent(borg.Owner, out var panel) && panel.Open)
                _wires.TogglePanel(borg.Owner, panel, false, user);

            _lock.Lock(borg.Owner, null, lockComp);
            _popup.PopupEntity(
                Loc.GetString("clockwork-borg-panel-locked", ("target", Identity.Entity(borg.Owner, EntityManager))),
                borg.Owner,
                user);
        }
    }

    #endregion
}
