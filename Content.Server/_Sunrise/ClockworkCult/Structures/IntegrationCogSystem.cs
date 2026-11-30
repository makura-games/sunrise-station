using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Wires;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Управляет шестернями интеграции в APC по Paradise DM (<c>apc.dm</c> и <c>clockwork_items.dm</c>):
/// двухэтапной установкой со вскрытием крышки, видимостью при осмотре,
/// отказом лома при закрытой панели, уничтожением при извлечении и разрядкой батареи примерно до 25%.
/// </summary>
public sealed partial class IntegrationCogSystem : EntitySystem
{
    [Dependency] private ClockworkPowerPulseSystem _powerPulse = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private ClockworkCultistSystem _cultistSystem = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<BatteryComponent> _batteryQuery = default!;
    [Dependency] private EntityQuery<PowerNetworkBatteryComponent> _netBatteryQuery = default!;
    [Dependency] private EntityQuery<WiresPanelComponent> _panelQuery = default!;
    [Dependency] private EntityQuery<IntegrationCogItemComponent> _cogItemQuery = default!;


    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ApcComponent, InteractUsingEvent>(OnApcInteractUsing);
        SubscribeLocalEvent<ApcComponent, OpenApcCoverCogDoAfterEvent>(OnOpenCoverDoAfter);
        SubscribeLocalEvent<ApcComponent, InstallIntegrationCogDoAfterEvent>(OnInstallCogDoAfter);
        SubscribeLocalEvent<ApcComponent, PryIntegrationCogDoAfterEvent>(OnPryCogDoAfter);
        SubscribeLocalEvent<IntegrationCogApcComponent, ExaminedEvent>(OnCogApcExamined);
        SubscribeLocalEvent<IntegrationCogApcComponent, ComponentShutdown>(OnCogShutdown);
    }

    private void OnCogShutdown(Entity<IntegrationCogApcComponent> ent, ref ComponentShutdown args)
    {
        // Возвращаем ЛКП способность заряжать батарею при снятии/разрушении шестерни.
        if (_netBatteryQuery.TryGetComponent(ent.Owner, out var netBattery))
            netBattery.CanCharge = true;
    }

    private void OnCogApcExamined(Entity<IntegrationCogApcComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _panelQuery.TryGetComponent(ent.Owner, out var panel) && panel.Open)
        {
            args.PushMarkup(Loc.GetString("clockwork-integration-cog-examined-open"));
        }

        if (_cultistSystem.IsCultist(args.Examiner))
        {
            args.PushMarkup(Loc.GetString("clockwork-integration-cog-examined-cultist"));
        }
    }

    private void OnApcInteractUsing(Entity<ApcComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        var used = args.Used;

        if (_cogItemQuery.HasComponent(used))
        {
            if (TryStartInstallCog(ent, used, user))
            {
                args.Handled = true;
                return;
            }
        }

        if (TryComp<IntegrationCogApcComponent>(ent.Owner, out var installedCog) && _tool.HasQuality(used, installedCog.PryingQuality))
        {
            if (TryStartPryCog(ent, used, user))
            {
                args.Handled = true;
                return;
            }
        }
    }

    public bool CanInstallCog(Entity<ApcComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistSystem.IsCultist(user))
            return false;

        if (HasComp<IntegrationCogApcComponent>(ent.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-already-has"), ent.Owner, user, PopupType.SmallCaution);
            return false;
        }

        return true;
    }

    public bool TryStartInstallCog(Entity<ApcComponent> ent, EntityUid used, EntityUid user)
    {
        if (!CanInstallCog(ent, user))
            return false;

        if (!_cogItemQuery.TryGetComponent(used, out var item))
            return false;

        // Этап 1 (apc.dm:753-767): если крышка ЛКП закрыта — сначала взламываем/открываем крышку за 4с.
        if (_panelQuery.TryGetComponent(ent.Owner, out var panel) && !panel.Open)
        {
            var openArgs = new DoAfterArgs(EntityManager, user, item.SliceCoverDuration, new OpenApcCoverCogDoAfterEvent(), ent.Owner, target: ent.Owner, used: used)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            };

            _audio.PlayPvs(item.SliceCoverSound, ent.Owner);
            _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-slicing-cover"), ent.Owner, user);
            return _doAfter.TryStartDoAfter(openArgs);
        }

        // Этап 2 (apc.dm:768-787): при открытой крышке вставляем шестерню внутрь за 7с.
        var installArgs = new DoAfterArgs(EntityManager, user, item.InstallCogDuration, new InstallIntegrationCogDoAfterEvent(), ent.Owner, target: ent.Owner, used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _audio.PlayPvs(item.ClickSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-installing"), ent.Owner, user);
        return _doAfter.TryStartDoAfter(installArgs);
    }

    private void OnOpenCoverDoAfter(Entity<ApcComponent> ent, ref OpenApcCoverCogDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (!CanInstallCog(ent, args.User, quiet: true))
            return;

        if (_panelQuery.TryGetComponent(ent.Owner, out var panel) && !panel.Open)
        {
            _wires.TogglePanel(ent.Owner, panel, true, args.User);
            _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-cover-sliced"), ent.Owner, args.User);
        }
    }

    private void OnInstallCogDoAfter(Entity<ApcComponent> ent, ref InstallIntegrationCogDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (!CanInstallCog(ent, args.User, quiet: true))
            return;

        if (_panelQuery.TryGetComponent(ent.Owner, out var panel) && !panel.Open)
            return;

        if (args.Used != null)
            QueueDel(args.Used.Value);

        var cog = EnsureComp<IntegrationCogApcComponent>(ent.Owner);

        // После установки закрываем крышку ЛКП (apc.dm:783).
        if (panel != null && panel.Open)
            _wires.TogglePanel(ent.Owner, panel, false, args.User);

        if (cog.InstallSound != null)
            _audio.PlayPvs(cog.InstallSound, ent.Owner);

        _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-installed"), ent.Owner, args.User);
    }

    public bool CanPryCog(Entity<ApcComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!HasComp<IntegrationCogApcComponent>(ent.Owner))
            return false;

        if (_cultistSystem.IsCultist(user))
            return false;

        // Если панель закрыта — выходим молча, чтобы не сливать наличие шестерни тыканьем ломом.
        if (!_panelQuery.TryGetComponent(ent.Owner, out var panel) || !panel.Open)
            return false;

        return true;
    }

    public bool TryStartPryCog(Entity<ApcComponent> ent, EntityUid tool, EntityUid user)
    {
        if (!CanPryCog(ent, user))
            return false;

        _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-prying"), ent.Owner, user);
        return _tool.UseTool(
            tool,
            user,
            ent.Owner,
            Comp<IntegrationCogApcComponent>(ent.Owner).PryCogDurationSeconds,
            new[] { Comp<IntegrationCogApcComponent>(ent.Owner).PryingQuality },
            new PryIntegrationCogDoAfterEvent());
    }

    private void OnPryCogDoAfter(Entity<ApcComponent> ent, ref PryIntegrationCogDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (!CanPryCog(ent, args.User, quiet: true) || args.Used == null ||
            !_tool.HasQuality(args.Used.Value, Comp<IntegrationCogApcComponent>(ent.Owner).PryingQuality))
            return;

        if (!TryComp<IntegrationCogApcComponent>(ent.Owner, out var cog))
            return;

        var prySound = cog.PrySound;

        // По эталону apc.dm:880-883 шестерня при выковыривании ломается и уничтожается (не дропается целой).
        RemComp<IntegrationCogApcComponent>(ent.Owner);

        if (prySound != null)
            _audio.PlayPvs(prySound, ent.Owner);

        _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-pried"), ent.Owner, args.User);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var rule = _ruleSystem.GetRule();
        var curTime = _timing.CurTime;
        var cogQuery = EntityQueryEnumerator<IntegrationCogApcComponent, TransformComponent, ApcComponent>();
        while (cogQuery.MoveNext(out var apcUid, out var cog, out var apcXform, out var apc))
        {
            if (curTime < cog.NextPulse)
                continue;

            cog.NextPulse = curTime + cog.PulseInterval;

            var hasNetBattery = _netBatteryQuery.TryGetComponent(apcUid, out var netBattery);

            if (!apc.MainBreakerEnabled)
            {
                if (hasNetBattery)
                    netBattery!.CanCharge = true;
                continue;
            }

            if (!_batteryQuery.TryGetComponent(apcUid, out var battery) || battery.MaxCharge <= 0)
                continue;

            var (currentCharge, maxCharge) = _battery.GetCharge(apcUid);
            var chargeRatio = maxCharge > 0 ? currentCharge / maxCharge : 0;

            if (chargeRatio > cog.SiphonThreshold)
            {
                // Блокируем зарядку батареи ЛКП от сети, пока заряд выше порога (~25%), и активно тратим заряд.
                if (hasNetBattery)
                    netBattery!.CanCharge = false;

                if (rule != null)
                    _powerPulse.QueuePower(cog.PowerPerPulse);

                _battery.UseCharge((apcUid, battery), cog.EnergyDrain);

                if (cog.NextWhoosh == TimeSpan.Zero)
                    cog.NextWhoosh = ScheduleWhoosh(curTime, cog);

                if (curTime >= cog.NextWhoosh)
                {
                    if (cog.WhooshSound != null)
                        _audio.PlayPvs(cog.WhooshSound, apcUid);

                    Spawn(cog.SteamEffectPrototype, apcXform.Coordinates);
                    cog.NextWhoosh = ScheduleWhoosh(curTime, cog);
                }
            }
            else if (hasNetBattery)
            {
                // Ниже порога ~25% позволяем ЛКП немного подзарядиться, удерживая уровень около ~25%.
                netBattery!.CanCharge = true;
            }
        }
    }

    private TimeSpan ScheduleWhoosh(TimeSpan now, IntegrationCogApcComponent cog)
    {
        var minimum = Math.Max(0, (int) cog.WhooshMinInterval.TotalSeconds);
        var maximum = Math.Max(minimum, (int) cog.WhooshMaxInterval.TotalSeconds);
        return now + TimeSpan.FromSeconds(_random.Next(minimum, maximum + 1));
    }

}
