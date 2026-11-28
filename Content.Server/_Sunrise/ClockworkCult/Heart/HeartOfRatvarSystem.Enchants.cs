using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Database;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    private void InitializeEnchants()
    {
        SubscribeLocalEvent<HeartOfRatvarComponent, InteractHandEvent>(OnHeartInteractHand);
        SubscribeLocalEvent<HeartOfRatvarComponent, GetVerbsEvent<ActivationVerb>>(AddHeartVerbs);
        SubscribeLocalEvent<HeartOfRatvarComponent, ExaminedEvent>(OnHeartExamined);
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
                if (!IsAudioStreamActive(heart.TickAudioStream))
                    heart.TickAudioStream = _audio.PlayPvs(heart.TickSound, uid, AudioParams.Default.WithMaxDistance(7f).WithRolloffFactor(2.5f))?.Entity;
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

        _damageable.TryChangeDamage(uid, heart.SelfHealDamage, ignoreResistances: true);

        heart.PulseCount++;
        var pulseRange = heart.CaptureRange;
        if (heart.CaptureRange < heart.MaxCaptureRange)
            heart.CaptureRange = MathF.Min(heart.MaxCaptureRange, heart.CaptureRange + heart.CaptureRangeStep);

        if (!IsAudioStreamActive(heart.PulseAudioStream))
            heart.PulseAudioStream = _audio.PlayPvs(heart.HeartBeatSound, uid, AudioParams.Default.WithMaxDistance(7f + pulseRange))?.Entity;
        Spawn(heart.PulseEffectPrototype, xform.Coordinates);

        if (_activeEnchantQuery.TryGetComponent(uid, out var activeEnchant))
        {
            heart.Overheated = true;

            if (activeEnchant.EnchantId == heart.EmpEnchantId)
            {
                var mapCoords = _transform.ToMapCoordinates(xform.Coordinates);
                _lookupBuffer.Clear();
                _lookup.GetEntitiesInRange(xform.Coordinates, pulseRange, _lookupBuffer);
                foreach (var entity in _lookupBuffer)
                {
                    if (_cultistQuery.HasComponent(entity) || _bibleUserQuery.HasComponent(entity))
                        continue;

                    if (!_mobStateQuery.TryGetComponent(entity, out var mobState) || !_mobState.IsAlive(entity, mobState))
                        continue;

                    ApplyEmpToMobAndEquipment(entity, 50000f, TimeSpan.FromSeconds(15), uid);
                }

                Spawn(SharedEmpSystem.EmpPulseEffectPrototype, mapCoords);
                _audio.PlayPvs(SharedEmpSystem.EmpSound, uid);
                _expandingWave.SpawnEmpWave(mapCoords, pulseRange);
            }
            else if (activeEnchant.EnchantId == heart.HealEnchantId)
            {
                _expandingWave.SpawnHeartHealWave(_transform.ToMapCoordinates(xform.Coordinates), pulseRange);

                var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
                while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
                {
                    if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                        continue;

                    if (!_transform.InRange(cultistXform.Coordinates, xform.Coordinates, pulseRange))
                        continue;

                    _damageable.TryChangeDamage(cultistUid, EnchantPulseHealDamage, true);

                    if (_bloodstreamQuery.TryGetComponent(cultistUid, out var bloodstream))
                    {
                        _bloodstream.TryModifyBleedAmount((cultistUid, bloodstream), -bloodstream.BleedAmount);
                        var solution = new Solution();
                        solution.AddReagent(EpinephrineReagent, 5);
                        _bloodstream.TryAddToBloodstream(cultistUid, solution);
                    }
                }
            }
            else if (activeEnchant.EnchantId == heart.StunEnchantId)
            {
                _expandingWave.SpawnHeartStunWave(_transform.ToMapCoordinates(xform.Coordinates), pulseRange);

                _lookupBuffer.Clear();
                _lookup.GetEntitiesInRange(xform.Coordinates, pulseRange, _lookupBuffer);
                foreach (var entity in _lookupBuffer)
                {
                    if (_cultistQuery.HasComponent(entity) || _bibleUserQuery.HasComponent(entity))
                        continue;

                    if (!_mobStateQuery.TryGetComponent(entity, out var mobState) || !_mobState.IsAlive(entity, mobState))
                        continue;

                    if (_borgQuery.HasComponent(entity))
                    {
                        _emp.TryEmpEffects(entity, 50000f, TimeSpan.FromSeconds(15), uid);
                        continue;
                    }

                    _stun.TryAddParalyzeDuration(entity, TimeSpan.FromSeconds(8));
                    _statusEffects.TryAddStatusEffectDuration(entity, heart.MutedStatusEffect, TimeSpan.FromSeconds(10));
                    _statusEffects.TryAddStatusEffectDuration(entity, heart.RatvarianLanguageStatusEffect, TimeSpan.FromSeconds(20));
                }
            }

            _itemEnchant.TryDisenchant((uid, activeEnchant));
        }
        else
        {
            heart.Overheated = false;

            _worldConversion.ConvertArea(xform.Coordinates, pulseRange, heart.ConversionMap);

            var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
            while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
            {
                if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                    continue;

                if (_transform.InRange(cultistXform.Coordinates, xform.Coordinates, pulseRange))
                    _damageable.TryChangeDamage(cultistUid, BasicPulseHealDamage, true);
            }
        }

        Dirty(uid, heart);
    }

    private void OnHeartInteractHand(Entity<HeartOfRatvarComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.CurseDial && TryFindNearbyDial(ent, out var dial))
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

    private void AddHeartVerbs(Entity<HeartOfRatvarComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (!_cultistQuery.HasComponent(user))
            return;

        if (ent.Comp.CurseDial && TryFindNearbyDial(ent, out var dial))
        {
            var dialEnt = dial;
            args.Verbs.Add(new ActivationVerb
            {
                Text = Loc.GetString("clockwork-heart-verb-install-dial"),
                Act = () => TryStartInstallPart(ent, dialEnt, user),
                Impact = LogImpact.Medium,
            });
        }

        if (!ent.Comp.CurseDial)
        {
            args.Verbs.Add(new ActivationVerb
            {
                Text = Loc.GetString("clockwork-heart-verb-enchant"),
                Act = () => TryOpenHeartEnchantMenu(ent, user),
                Impact = LogImpact.Low,
            });
        }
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

    private void OnHeartExamined(Entity<HeartOfRatvarComponent> ent, ref ExaminedEvent args)
    {
        var isCultist = _cultistQuery.HasComponent(args.Examiner);

        if (ent.Comp.TotalCurses > 0)
        {
            if (ent.Comp.CurseDial)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-dial-cult" : "clockwork-heart-examine-dial-crew"));
            if (ent.Comp.CurseUpper)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-upper-cult" : "clockwork-heart-examine-upper-crew"));
            if (ent.Comp.CurseLower)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-lower-cult" : "clockwork-heart-examine-lower-crew"));
        }
        else if (isCultist && !ent.Comp.Summoning)
        {
            args.PushMarkup(Loc.GetString("clockwork-heart-examine-ready", ("cost", ent.Comp.SummonArkPowerCost)));
        }

        if (isCultist && ent.Comp.Overheated)
            args.PushMarkup(Loc.GetString("clockwork-heart-examine-overheated"));
    }

    /// <summary>
    /// Применяет ЭМИ к живому не-культисту и предметам в его контейнерах (руки, инвентарь, рюкзаки, батарея борга),
    /// не затрагивая стационарную электронику и освещение комнаты.
    /// </summary>
    private void ApplyEmpToMobAndEquipment(EntityUid mobUid, float energyConsumption, TimeSpan duration, EntityUid sourceUid)
    {
        _emp.TryEmpEffects(mobUid, energyConsumption, duration, sourceUid);

        _empContainerQueue.Clear();
        _empContainerQueue.Enqueue(mobUid);

        var visited = 0;
        while (_empContainerQueue.Count > 0 && visited < 128)
        {
            visited++;
            var current = _empContainerQueue.Dequeue();
            if (!_containerManagerQuery.TryGetComponent(current, out var containerManager))
                continue;

            foreach (var container in containerManager.Containers.Values)
            {
                if (container.ContainedEntities.Count == 0)
                    continue;

                _empItemBuffer.Clear();
                _empItemBuffer.AddRange(container.ContainedEntities);
                foreach (var contained in _empItemBuffer)
                {
                    if (TerminatingOrDeleted(contained) || EntityManager.IsQueuedForDeletion(contained))
                        continue;

                    if (_cultistQuery.HasComponent(contained) || _bibleUserQuery.HasComponent(contained))
                        continue;

                    _emp.TryEmpEffects(contained, energyConsumption, duration, sourceUid);

                    if (_containerManagerQuery.HasComponent(contained))
                        _empContainerQueue.Enqueue(contained);
                }
            }
        }
    }
}
