using System.Linq;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.Soul;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Shared.StatusEffectNew;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared._Sunrise.EntityEffects.Effects.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Guardian.Components;
using Content.Shared.Humanoid;
using Content.Shared.NukeOps;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Robust.Shared.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Robust.Shared.Player;
using Content.Shared.Stunnable;
using Robust.Server.Audio;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Управляет прогрессом ритуала, обращением и извлечением душ на заводном алтаре.
/// </summary>
public sealed partial class ClockworkAltarSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private Content.Shared.Gibbing.GibbingSystem _gibbing = default!;
    [Dependency] private Content.Shared.Body.BodySystem _body = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private Content.Shared.EntityEffects.SharedEntityEffectsSystem _effects = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SoulCaptureSystem _soulCapture = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private ClockworkPowerPopupSystem _powerPopup = default!;
    [Dependency] private ClockworkCultistSystem _cultistSystem = default!;
    [Dependency] private HeartOfRatvarSystem _heartSystem = default!;

    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkAltarComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<ClockworkAltarComponent, DisguiseStateChangedEvent>(OnDisguiseChanged);
        SubscribeLocalEvent<ClockworkAltarComponent, UnstrappedEvent>(OnUnstrapped);
    }

    private void OnDisguiseChanged(Entity<ClockworkAltarComponent> ent, ref DisguiseStateChangedEvent args)
    {
        if (!args.Disguised)
            return;

        _heartSystem.ForceCloseAltarConfirmDialog(ent.Owner);
        ResetAltar(ent.Owner, ent.Comp, Transform(ent).Anchored);
    }

    private void OnUnstrapped(Entity<ClockworkAltarComponent> ent, ref UnstrappedEvent args)
    {
        ResetAltar(ent.Owner, ent.Comp, Transform(ent).Anchored);
    }

    private void OnAnchorChanged(Entity<ClockworkAltarComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored)
        {
            _heartSystem.ForceCloseAltarConfirmDialog(ent.Owner);
            ResetAltar(ent.Owner, ent.Comp, isAnchored: false);
            return;
        }

        _appearance.SetData(ent.Owner, ClockworkAltarVisuals.State, ClockworkAltarVisualState.Idle);
    }

    private void ResetAltar(EntityUid altarUid, ClockworkAltarComponent altar, bool isAnchored, bool completed = false)
    {
        if (!completed && altar.RitualSeconds > 0)
            _popup.PopupEntity(Loc.GetString("clockwork-altar-stopped"), altarUid);

        altar.RitualVictim = null;
        altar.ExtractingSoul = false;
        altar.RitualSeconds = 0;
        _appearance.SetData(altarUid,
            ClockworkAltarVisuals.State,
            isAnchored ? ClockworkAltarVisualState.Idle : ClockworkAltarVisualState.Off);
    }

    public bool CanRitualTarget(ClockworkAltarComponent altar, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
            !_mobStateQuery.HasComp(target) || !TryComp<HumanoidProfileComponent>(target, out var profile) ||
            _cultistSystem.IsCultist(target) || HasComp<BorgChassisComponent>(target) ||
            HasComp<SiliconLawBoundComponent>(target) || HasComp<NukeOperativeComponent>(target) ||
            altar.ExcludedSpecies.Contains(profile.Species))
            return false;

        if (TryComp<GuardianComponent>(target, out var guardian) &&
            (guardian.Host is not { } host || !_cultistSystem.IsCultist(host)))
            return false;

        if (!_mind.TryGetMind(target, out var mind, out _))
        {
            if (!TryComp<MindContainerComponent>(target, out var container) ||
                (container.LastMind ?? container.LastMindStored) is not { } previous)
                return false;

            mind = previous;
        }

        return !Exists(mind) || (!_roles.MindHasRole<NukeopsRoleComponent>(mind) &&
                                 !_roles.MindHasRole<NinjaRoleComponent>(mind) &&
                                 !_roles.MindHasRole<WizardRoleComponent>(mind));
    }

    private void HealGroup(EntityUid victim, List<ProtoId<DamageTypePrototype>> types, int amount)
    {
        _effects.TryApplyEffect(victim, new SunrisePriorityHealing
        {
            Amount = amount,
            Types = types,
            IgnoreGlobalModifiers = true,
        });
    }

    private void ProcessRitualTick(
        EntityUid altarUid,
        ClockworkAltarComponent altar,
        TransformComponent altarXform,
        EntityUid victim,
        ClockworkCultRuleComponent rule)
    {
        altar.RitualSeconds++;
        _appearance.SetData(altarUid, ClockworkAltarVisuals.State, ClockworkAltarVisualState.Active);

        if (altar.RitualSeconds == 1)
        {
            _popup.PopupEntity(Loc.GetString("clockwork-altar-glowing"), altarUid);
            _popup.PopupEntity(Loc.GetString("clockwork-altar-invading-mind"), victim, victim, PopupType.LargeCaution);
        }

        var converting = altar.RitualSeconds == altar.ConvertThresholdSeconds &&
                         !_mobState.IsDead(victim) && _cultistSystem.CanConvertToClockwork(victim);
        var extracting = altar.ExtractingSoul && altar.RitualSeconds >= altar.SoulExtractThresholdSeconds;
        if ((converting || extracting) && _soulCapture.IsCaptureRoleBanned(victim, "ClockworkCultist") &&
            _mind.TryGetMind(victim, out var bannedMind, out var mind))
        {
            _gibbing.Gib(victim);
            if (!EntityManager.IsQueuedForDeletion(victim) && !TerminatingOrDeleted(victim))
            {
                ResetAltar(altarUid, altar, altarXform.Anchored);
                return;
            }

            _mind.TransferTo(bannedMind, null, ghostCheckOverride: true, createGhost: true, mind: mind);
            _soulCapture.BeginSoulSearch(Spawn(altar.SoulVesselPrototype, altarXform.Coordinates));
            CompleteSacrifice(altarUid, altar, altarXform, victim, rule);
            return;
        }

        if (converting)
        {
            if (_cultistSystem.TryConvertCultist(victim, giveConversionItem: true, rule: rule))
            {
                HealGroup(victim, altar.PhysicalDamageTypes, altar.ConversionHealingPerGroup);
                HealGroup(victim, altar.ThermalDamageTypes, altar.ConversionHealingPerGroup);
                _status.TryAddStatusEffectDuration(victim, "StatusEffectBlindness", altar.ConversionBlindnessDuration);
                _stun.TryAddParalyzeDuration(victim, altar.ConversionParalyzeDuration);

                altar.RitualSeconds = 0;
                _buckle.Unbuckle(victim, null);

                if (_mind.TryGetMind(victim, out var converted, out _) &&
                    _cultistSystem.RewardConversion(converted, rule, altar.ConvertPower))
                    _powerPopup.ShowPopup(altarUid, altar.ConvertPower);

                if (altar.ConvertSound != null)
                    _audio.PlayPvs(altar.ConvertSound, altarUid);

                _popup.PopupEntity(Loc.GetString("clockwork-altar-belong-to-me"), victim, victim, PopupType.Large);
            }
            else
            {
                ResetAltar(altarUid, altar, altarXform.Anchored);
            }

            return;
        }

        if (altar.RitualSeconds < altar.ConvertThresholdSeconds)
            return;

        if (altar.RitualSeconds == altar.ConvertThresholdSeconds)
        {
            altar.ExtractingSoul = true;
            _popup.PopupEntity(Loc.GetString("clockwork-altar-corrupting-target", ("victim", victim)), altarUid);
            _popup.PopupEntity(Loc.GetString("clockwork-altar-corrupting-self"),
                victim,
                victim,
                PopupType.LargeCaution);
            _stun.TryAddParalyzeDuration(victim, altar.SoulExtractionParalyzeDuration);
            return;
        }

        if (!altar.ExtractingSoul)
        {
            ResetAltar(altarUid, altar, altarXform.Anchored);
            return;
        }

        if (altar.RitualSeconds < altar.SoulExtractThresholdSeconds)
        {
            _damageable.TryChangeDamage(victim, altar.SoulExtractionDamage, origin: altarUid, ignoreVariance: true);
            return;
        }

        if (!_mind.TryGetMind(victim, out _, out _) &&
            !_body.EnumerateOrgans<Content.Shared.Body.Components.BrainComponent>(victim).Any())
        {
            ResetAltar(altarUid, altar, altarXform.Anchored);
            return;
        }

        var coords = altarXform.Coordinates;
        var soulVessel = Spawn(altar.SoulVesselPrototype, coords);

        if (!_soulCapture.TryConsumeSoul(soulVessel, victim, altar.SoulConsumption, out _))
        {
            QueueDel(soulVessel);
            ResetAltar(altarUid, altar, altarXform.Anchored);
            return;
        }

        if (_mind.TryGetMind(soulVessel, out var mindId, out _))
        {
            if (_cultistSystem.RewardConversion(mindId, rule, altar.ConvertPower))
                _powerPopup.ShowPopup(altarUid, altar.ConvertPower);
            if (_roles.MindHasRole<RevolutionaryRoleComponent>(mindId))
                _roles.MindRemoveRole<RevolutionaryRoleComponent>(mindId);
            if (TryComp<ClockworkCultistComponent>(soulVessel, out var cultist) &&
                TryComp<ActorComponent>(soulVessel, out var actor))
                _audio.PlayEntity(cultist.GreetingSound, Filter.SinglePlayer(actor.PlayerSession), soulVessel, false);
        }
        CompleteSacrifice(altarUid, altar, altarXform, victim, rule);
    }

    private void CompleteSacrifice(EntityUid altarUid,
        ClockworkAltarComponent altar,
        TransformComponent altarXform,
        EntityUid victim,
        ClockworkCultRuleComponent rule)
    {
        _ruleSystem.CheckStageProgression(rule);
        var coords = altarXform.Coordinates;
        _popup.PopupCoordinates(Loc.GetString("clockwork-altar-soul-extracted", ("victim", victim)), coords);
        if (altar.SoulExtractSound != null)
            _audio.PlayPvs(altar.SoulExtractSound, coords);

        _ruleSystem.AdjustClockworkPower(altar.SoulExtractPower, rule);
        _powerPopup.ShowPopup(altarUid, altar.SoulExtractPower);
        ResetAltar(altarUid, altar, altarXform.Anchored, completed: true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var rule = _ruleSystem.GetRule();
        if (rule == null)
            return;

        var curTime = _timing.CurTime;
        var altarQuery = EntityQueryEnumerator<ClockworkAltarComponent, TransformComponent, StrapComponent>();
        while (altarQuery.MoveNext(out var altarUid, out var altar, out var altarXform, out var strap))
        {
            if (Paused(altarUid) || curTime < altar.NextSecond)
                continue;

            altar.NextSecond = curTime + altar.TickInterval;

            var isAnchored = altarXform.Anchored;
            var isDisguised = _disguise.IsDisguised(altarUid);

            var victim = EntityUid.Invalid;
            foreach (var buckled in strap.BuckledEntities)
            {
                victim = buckled;
                break;
            }

            var hasVictim = victim != EntityUid.Invalid && CanRitualTarget(altar, victim);

            if (altar.RitualVictim != victim)
                ResetAltar(altarUid, altar, isAnchored);

            var hasNearCultist = altar.ExtractingSoul;
            if (!hasNearCultist && isAnchored && !isDisguised && hasVictim)
            {
                var cultistQuery =
                    EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent, MobStateComponent>();
                while (cultistQuery.MoveNext(out var cultistUid, out _, out var cultistXform, out var mobState))
                {
                    if (cultistUid == victim)
                        continue;

                    if (_mobState.IsAlive(cultistUid, mobState) &&
                        _transform.InRange(cultistXform.Coordinates,
                            altarXform.Coordinates,
                            altar.RitualParticipantRange))
                    {
                        hasNearCultist = true;
                        break;
                    }
                }
            }

            if (!isAnchored || isDisguised || !hasVictim || !hasNearCultist)
            {
                ResetAltar(altarUid, altar, isAnchored);
                continue;
            }

            altar.RitualVictim = victim;
            ProcessRitualTick(altarUid, altar, altarXform, victim, rule);
        }
    }
}
