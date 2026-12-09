using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.Soul;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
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
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private DamageableSystem _damageable = default!;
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
        SubscribeLocalEvent<ClockworkAltarComponent, UnstrappedEvent>(OnUnstrapped);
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

    private void ResetAltar(EntityUid altarUid, ClockworkAltarComponent altar, bool isAnchored)
    {
        altar.RitualVictim = null;
        if (altar.RitualSeconds > 0)
        {
            altar.RitualSeconds = 0;
            _appearance.SetData(altarUid,
                ClockworkAltarVisuals.State,
                isAnchored ? ClockworkAltarVisualState.Idle : ClockworkAltarVisualState.Off);
            _popup.PopupEntity(Loc.GetString("clockwork-altar-stopped"), altarUid);
        }
        else
        {
            _appearance.SetData(altarUid,
                ClockworkAltarVisuals.State,
                isAnchored ? ClockworkAltarVisualState.Idle : ClockworkAltarVisualState.Off);
        }
    }

    private bool HasMindHistory(EntityUid target)
    {
        if (_mind.TryGetMind(target, out _, out _))
            return true;

        // Уход в призрака не стирает факт того, что в теле прежде находился разум.
        return TryComp<MindContainerComponent>(target, out var container) &&
               (container.LastMind != null || container.LastMindStored != null);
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

        var isDead = _mobState.IsDead(victim);
        var canConvert = !isDead && _cultistSystem.CanConvertToClockwork(victim);

        if (altar.RitualSeconds >= altar.ConvertThresholdSeconds && canConvert)
        {
            if (_cultistSystem.TryConvertCultist(victim, giveConversionItem: true, rule: rule))
            {
                _damageable.TryChangeDamage(victim, -altar.ConversionHealing, true);
                _stun.TryAddParalyzeDuration(victim, altar.ConversionParalyzeDuration);
                _buckle.TryUnbuckle(victim, victim);

                _ruleSystem.AdjustClockworkPower(altar.ConvertPower, rule);
                _powerPopup.ShowPopup(altarUid, altar.ConvertPower);

                if (altar.ConvertSound != null)
                    _audio.PlayPvs(altar.ConvertSound, altarUid);

                _popup.PopupEntity(Loc.GetString("clockwork-altar-belong-to-me"), victim, victim, PopupType.Large);
                altar.RitualSeconds = 0;
                _appearance.SetData(altarUid, ClockworkAltarVisuals.State, ClockworkAltarVisualState.Idle);
            }

            return;
        }

        if (altar.RitualSeconds >= altar.ConvertThresholdSeconds && !canConvert)
        {
            if (altar.RitualSeconds == altar.ConvertThresholdSeconds)
            {
                _popup.PopupEntity(Loc.GetString("clockwork-altar-corrupting-target", ("victim", victim)), altarUid);
                _popup.PopupEntity(Loc.GetString("clockwork-altar-corrupting-self"),
                    victim,
                    victim,
                    PopupType.LargeCaution);
                _stun.TryAddParalyzeDuration(victim, altar.SoulExtractionParalyzeDuration);
            }

            if (altar.RitualSeconds < altar.SoulExtractThresholdSeconds)
            {
                _damageable.TryChangeDamage(victim, altar.SoulExtractionDamage, origin: altarUid);
            }
            else
            {
                var coords = altarXform.Coordinates;
                var soulVessel = Spawn(altar.SoulVesselPrototype, coords);

                if (!_soulCapture.TryConsumeSoul(soulVessel, victim, altar.SoulConsumption, out _))
                {
                    QueueDel(soulVessel);
                    ResetAltar(altarUid, altar, altarXform.Anchored);
                    return;
                }

                // MindAddedMessage уже обращает сосуд; завершаем очистку прежней роли и приветствие.
                if (_mind.TryGetMind(soulVessel, out var mindId, out _))
                {
                    if (_roles.MindHasRole<RevolutionaryRoleComponent>(mindId))
                        _roles.MindRemoveRole<RevolutionaryRoleComponent>(mindId);
                    if (TryComp<ClockworkCultistComponent>(soulVessel, out var cultist) &&
                        TryComp<ActorComponent>(soulVessel, out var actor))
                        _audio.PlayEntity(cultist.GreetingSound, Filter.SinglePlayer(actor.PlayerSession), soulVessel, false);
                }
                _ruleSystem.CheckStageProgression(rule);

                _popup.PopupCoordinates(Loc.GetString("clockwork-altar-soul-extracted", ("victim", victim)), coords);
                if (altar.SoulExtractSound != null)
                    _audio.PlayPvs(altar.SoulExtractSound, coords);

                _ruleSystem.AdjustClockworkPower(altar.SoulExtractPower, rule);
                _powerPopup.ShowPopup(altarUid, altar.SoulExtractPower);
                altar.RitualSeconds = 0;
                _appearance.SetData(altarUid, ClockworkAltarVisuals.State, ClockworkAltarVisualState.Idle);
            }
        }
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
            if (curTime < altar.NextSecond)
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

            var isCultistVictim = victim != EntityUid.Invalid && _cultistSystem.IsCultist(victim);
            var hasVictim = victim != EntityUid.Invalid && !isCultistVictim &&
                            _mobStateQuery.HasComponent(victim) && HasMindHistory(victim);

            if (altar.RitualVictim != victim)
                ResetAltar(altarUid, altar, isAnchored);

            // На 2-й фазе (извлечение души) присутствие культиста рядом уже не требуется (как в эталоне Paradise).
            var inSecondStage = altar.RitualSeconds >= altar.ConvertThresholdSeconds;
            var hasNearCultist = inSecondStage;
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
