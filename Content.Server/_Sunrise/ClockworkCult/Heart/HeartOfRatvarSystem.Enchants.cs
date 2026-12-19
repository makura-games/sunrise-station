using Content.Shared._Sunrise.EntityEffects.Effects.Damage;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Emp;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    [Dependency] private SharedHeartOfRatvarSystem _sharedHeart = default!;

    private void InitializeEnchants()
    {
        SubscribeLocalEvent<HeartOfRatvarComponent, InteractHandEvent>(OnHeartInteractHand);
        SubscribeLocalEvent<HeartOfRatvarComponent, ClockworkHeartInstallDialVerbEvent>(OnHeartInstallDialVerb);
        SubscribeLocalEvent<HeartOfRatvarComponent, ClockworkHeartEnchantVerbEvent>(OnHeartEnchantVerb);
    }

    private void UpdateHearts(TimeSpan curTime)
    {
        var heartQuery = EntityQueryEnumerator<HeartOfRatvarComponent, TransformComponent>();
        while (heartQuery.MoveNext(out var uid, out var heart, out var xform))
        {
            if (Paused(uid) || IsRitualUnavailable(uid))
                continue;

            // Пока печать циферблата не снята, Сердце не тикает и не пульсирует.
            if (heart.CurseDial)
                continue;

            if (curTime >= heart.NextTick)
            {
                heart.NextTick = curTime + heart.TickInterval;
                _audio.Stop(heart.TickAudioStream);
                heart.TickAudioStream = _audio.PlayPvs(heart.TickSound, uid)?.Entity;
            }

            if (curTime < heart.NextPulse)
                continue;

            heart.NextPulse = curTime + heart.PulseInterval;
            DoHeartPulse((uid, heart, xform));
        }
    }

    /// <summary>
    /// Выполняет один пульс Сердца: самолечение, визуальный эффект, звук, рост радиуса и эффект активной чары/конверсии.
    /// </summary>
    private void DoHeartPulse(Entity<HeartOfRatvarComponent, TransformComponent> ent)
    {
        var (uid, heart, xform) = ent;

        _effects.TryApplyEffect(uid, new SunrisePriorityHealing
        {
            Amount = heart.SelfHealAmount,
            IgnoreGlobalModifiers = true,
        });

        heart.PulseCount++;
        var pulseRange = heart.CaptureRange;
        if (heart.CaptureRange < heart.MaxCaptureRange)
            heart.CaptureRange = MathF.Min(heart.MaxCaptureRange, heart.CaptureRange + heart.CaptureRangeStep);

        if (!IsAudioStreamActive(heart.PulseAudioStream))
        {
            heart.PulseAudioStream = _audio.PlayPvs(heart.HeartBeatSound, uid, heart.HeartBeatSound.Params.WithMaxDistance(heart.HeartBeatSound.Params.MaxDistance + pulseRange))?.Entity;
            _clockworkWave.SpawnHeartbeatShockWave(uid);
        }
        if (heart.PulseEffectEntity is { } previousGlow && !TerminatingOrDeleted(previousGlow))
            Del(previousGlow);

        var glow = Spawn(heart.PulseEffectPrototype, xform.Coordinates);
        heart.PulseEffectEntity = glow;
        if (TryComp<ClockworkHeartPulseComponent>(glow, out var pulse))
        {
            pulse.StartTime = _timing.CurTime;
            Dirty(glow, pulse);
        }

        if (_activeEnchantQuery.TryGetComponent(uid, out var activeEnchant))
        {
            heart.Overheated = true;

            if (activeEnchant.EnchantId == heart.EmpEnchantId)
            {
                var mapCoords = _transform.ToMapCoordinates(xform.Coordinates);
                _areaEffects.TryPulse((uid, null), pulseRange, heart.EmpEffect);

                Spawn(SharedEmpSystem.EmpPulseEffectPrototype, mapCoords);
                _audio.PlayPvs(SharedEmpSystem.EmpSound, uid);
                _expandingWave.SpawnEmpWave(mapCoords, pulseRange);
            }
            else if (activeEnchant.EnchantId == heart.HealEnchantId)
            {
                _clockworkWave.SpawnHeartHealWave(_transform.ToMapCoordinates(xform.Coordinates), pulseRange);

                _areaEffects.TryPulse((uid, null), pulseRange, heart.HealingEffect);

            }
            else if (activeEnchant.EnchantId == heart.StunEnchantId)
            {
                _clockworkWave.SpawnHeartStunWave(_transform.ToMapCoordinates(xform.Coordinates), pulseRange);

                _areaEffects.TryPulse((uid, null), pulseRange, heart.StunEffect);
            }

            _itemEnchant.TryDisenchant((uid, activeEnchant));
        }
        else
        {
            heart.Overheated = false;

            _conversionPulse.TryPulse((uid, null), pulseRange, heart.ConversionMap);
            RaiseLocalEvent(new Content.Shared._Sunrise.ClockworkCult.ClockworkReconstructionEvent(
                xform.Coordinates, pulseRange, uid, heart.ReconstructionPenalty, heart.ReconstructionMechConversion));

            _areaEffects.TryPulse((uid, null), pulseRange);
        }

        DirtyField(uid, heart, nameof(HeartOfRatvarComponent.Overheated));
    }

    private void OnHeartInteractHand(Entity<HeartOfRatvarComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.CurseDial && _sharedHeart.TryFindNearbyDial(ent, out var dial))
        {
            if (TryStartInstallPart(ent, dial, args.User))
            {
                args.Handled = true;
                return;
            }
        }

        if (TryOpenHeartEnchantMenu(ent, args.User))
            args.Handled = true;
    }

    private void OnHeartInstallDialVerb(Entity<HeartOfRatvarComponent> ent, ref ClockworkHeartInstallDialVerbEvent args)
    {
        TryStartInstallPart(ent, args.Dial, args.User);
    }

    private void OnHeartEnchantVerb(Entity<HeartOfRatvarComponent> ent, ref ClockworkHeartEnchantVerbEvent args)
    {
        TryOpenHeartEnchantMenu(ent, args.User);
    }

    /// <summary>
    /// Открывает меню выбора чар для Сердца Ратвара.
    /// </summary>
    public bool TryOpenHeartEnchantMenu(Entity<HeartOfRatvarComponent> ent, EntityUid user)
    {
        if (!CanOpenHeartEnchantMenu(ent, user))
            return false;

        DoOpenHeartEnchantMenu(ent, user);
        return true;
    }

    /// <summary>
    /// Проверяет, можно ли открыть меню зачарования Сердца Ратвара.
    /// </summary>
    public bool CanOpenHeartEnchantMenu(Entity<HeartOfRatvarComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!TryComp<ActorComponent>(user, out _))
            return false;

        if (!_enchantableQuery.HasComponent(ent.Owner))
            return false;

        if (ent.Comp.CurseDial)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-heart-dial-required"), ent.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (ent.Comp.Overheated)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-heart-overheated"), ent.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    private void DoOpenHeartEnchantMenu(Entity<HeartOfRatvarComponent> ent, EntityUid user)
    {
        if (!_enchantableQuery.TryGetComponent(ent.Owner, out var enchantable))
            return;

        _itemEnchant.OpenEnchantSelectionMenu(ent.Owner, (ent.Owner, enchantable), user);
    }
}
