using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Silicons;

public sealed partial class ClockworkBorgUpgradeSystem
{
    #region SoulVessel Assembly & Cleanup

    public bool TryInsertSoulVesselIntoBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used)
    {
        if (!CanInsertSoulVesselIntoBorg(borg, user, used))
        {
            if (_vesselQuery.TryGetComponent(used, out var vesselComp)
                && !_scarabQuery.HasComp(borg.Owner)
                && borg.Comp.BrainEntity == null
                && (!_wiresPanelQuery.TryGetComponent(borg.Owner, out var panel) || panel.Open)
                && (!_cultistQuery.HasComp(user) || _scarabQuery.HasComp(user)))
            {
                _statusEffects.TryAddStatusEffectDuration(user, vesselComp.ConfusionStatusEffect, vesselComp.NonCultistConfusionDuration);
                _jittering.DoJitter(user, vesselComp.NonCultistJitterDuration, true);
            }

            return false;
        }

        return DoInsertSoulVesselIntoBorg(borg, user, used);
    }

    public bool CanInsertSoulVesselIntoBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!_vesselQuery.HasComp(used) || _scarabQuery.HasComp(borg.Owner))
            return false;

        if (borg.Comp.BrainEntity != null)
            return false;

        if (_wiresPanelQuery.TryGetComponent(borg.Owner, out var panel) && !panel.Open)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("borg-panel-not-open"), borg.Owner, user);
            return false;
        }

        if (!_cultistQuery.HasComp(user) || _scarabQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-borg-soul-vessel-not-cultist"), borg.Owner, user, PopupType.LargeCaution);
            return false;
        }

        if (!_mind.TryGetMind(used, out _, out _))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-borg-soul-vessel-empty"), borg.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    private bool DoInsertSoulVesselIntoBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used)
    {
        if (!_vesselQuery.TryGetComponent(used, out _))
            return false;

        _mind.TryGetMind(used, out var mindId, out var mindComp);
        if (!_container.Insert(used, borg.Comp.BrainContainer))
            return false;

        if (mindId != default && !_mind.TryGetMind(borg.Owner, out _, out _))
            _mind.TransferTo(mindId, borg.Owner, ghostCheckOverride: true, mind: mindComp);

        if (mindId != default && !_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
            _roles.MindAddRole(mindId, EnsureComp<ClockworkCultistComponent>(borg.Owner).MindRoleCultistPrototypeId);
        return true;
    }

    private bool TryReplaceBorgBrain(Entity<BorgChassisComponent> borg, EntProtoId vesselPrototype)
    {
        if (borg.Comp.BrainEntity is not { } brain || _vesselQuery.HasComp(brain))
            return true;

        // В норме разум находится в шасси. Мозг может получить свой разум напрямую.
        var hasBrainMind = _mind.TryGetMind(brain, out var brainMindId, out var brainMind);
        if (hasBrainMind && _mind.TryGetMind(borg.Owner, out _, out _))
            return false;

        var vessel = Spawn(vesselPrototype);
        if (!_borg.TryReplaceBrain(borg, vessel))
        {
            QueueDel(vessel);
            return false;
        }

        if (hasBrainMind)
            _mind.TransferTo(brainMindId, borg.Owner, mind: brainMind);

        QueueDel(brain);
        return true;
    }

    /// <summary>
    /// Полностью обращает шасси киборга в заводного служителя после установки заполненного сосуда души.
    /// </summary>
    public void ConvertBorgFromVessel(Entity<BorgChassisComponent> borg, ClockworkSoulVesselComponent vesselComp)
    {
        if (_scarabQuery.HasComp(borg.Owner) || _borg.IsReplacingBrain(borg.Owner))
            return;

        if (!ConvertBorgFull(borg, CreateVesselPreset(vesselComp)))
            return;

        _audio.PlayPvs(vesselComp.BorgConvertSound, borg.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-borg-converted"), borg.Owner, PopupType.Large);
    }

    /// <summary>Создаёт настройки обращения борга с независимым списком модулей.</summary>
    public static ClockworkBorgPreset CreateVesselPreset(ClockworkSoulVesselComponent vesselComp)
    {
        return new ClockworkBorgPreset
        {
            LawsetId = vesselComp.BorgLawsetId,
            Modules = new List<EntProtoId>(vesselComp.BorgModules),
            ModuleTag = vesselComp.BorgModuleTag,
            SpriteRsiPath = vesselComp.BorgSpriteRsiPath,
            BodyState = vesselComp.BorgBodyState,
            MovementState = vesselComp.BorgMovementState,
            UpgradeSound = vesselComp.BorgConvertSound,
        };
    }

    private void OnBorgBrainRemoved(Entity<ClockworkCultistComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!_borgQuery.TryGetComponent(ent.Owner, out var chassis) ||
            args.Container.ID != chassis.BrainContainerId ||
            _borg.IsReplacingBrain(ent.Owner))
        {
            return;
        }

        var brain = args.Entity;
        if (_vesselQuery.HasComp(brain))
            return;

        StripCultFromBrain(brain, ent.Owner);

        if (!_clockBorgQuery.HasComp(ent.Owner))
        {
            _cultist.TryDeconvertCultist(ent.Owner, silent: true);
            RemComp<BlockLawChangeComponent>(ent.Owner);
        }
    }

    private void OnBorgMobStateChanged(Entity<ClockworkCultistComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead ||
            _scarabQuery.HasComp(ent.Owner) ||
            !_borgQuery.TryGetComponent(ent.Owner, out var chassis))
        {
            return;
        }

        if (chassis.BrainEntity is { } brain && _vesselQuery.HasComp(brain))
            return;

        _cultist.TryDeconvertCultist(ent.Owner, silent: true);

        if (!_clockBorgQuery.HasComp(ent.Owner))
            RemComp<BlockLawChangeComponent>(ent.Owner);

        if (chassis.BrainEntity is { } regularBrain)
            StripCultFromBrain(regularBrain);
    }

    private void OnCultistGotInsertedIntoContainer(Entity<ClockworkCultistComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != StationAiCoreComponent.Container ||
            !_aiCoreQuery.TryComp(args.Container.Owner, out var core))
            return;

        ConvertStationAi((args.Container.Owner, core), ClockworkBorgPreset.Default.LawsetId);
    }

    private void OnClockworkBorgBrainInserted(Entity<ClockworkBorgComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!_borgQuery.TryGetComponent(ent.Owner, out var chassis) || args.Container.ID != chassis.BrainContainerId)
            return;

        SyncClockworkBorgCultist(ent.Owner);
    }

    private void OnClockworkBorgMindAdded(Entity<ClockworkBorgComponent> ent, ref MindAddedMessage args)
    {
        SyncClockworkBorgCultist(ent.Owner);
    }

    private void SyncClockworkBorgCultist(EntityUid borgUid)
    {
        if (_cultistQuery.HasComp(borgUid))
        {
            if (_mind.TryGetMind(borgUid, out var mindId, out _) &&
                !_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
            {
                _roles.MindAddRole(mindId, EnsureComp<ClockworkCultistComponent>(borgUid).MindRoleCultistPrototypeId);
            }

            return;
        }

        ApplyClockworkSiliconConversion(borgUid, ClockworkBorgPreset.Default.LawsetId, EnsureComp<ClockworkCultistComponent>(borgUid).MindRoleCultistPrototypeId);
    }

    private void StripCultFromBrain(EntityUid brain, EntityUid? chassis = null)
    {
        if (_cultistQuery.HasComp(brain))
            _cultist.TryDeconvertCultist(brain);

        if (_mind.TryGetMind(brain, out var mindId, out var mind) &&
            _roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
        {
            _roles.MindRemoveRole<ClockworkCultistRoleComponent>((mindId, mind));
        }

        if (chassis != null &&
            _mind.TryGetMind(chassis.Value, out var chassisMindId, out var chassisMind) &&
            _roles.MindHasRole<ClockworkCultistRoleComponent>(chassisMindId))
        {
            _roles.MindRemoveRole<ClockworkCultistRoleComponent>((chassisMindId, chassisMind));
        }
    }

    #endregion
}
