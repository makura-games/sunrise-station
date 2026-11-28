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
/// Handles integration cogs on APCs per Paradise DM (<c>apc.dm</c> + <c>clockwork_items.dm</c>):
/// 2-stage installation (slice cover open -> install cog and close cover), examine visibility,
/// silent crowbar rejection on closed panels, destructive crowbar removal, and battery draining to ~25%.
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

    private static readonly ProtoId<ToolQualityPrototype> PryingQuality = "Prying";
    private static readonly SoundSpecifier SliceCoverSound = new SoundPathSpecifier("/Audio/Items/crowbar.ogg");
    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/Machines/button.ogg");
    private static readonly TimeSpan SliceCoverDuration = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan InstallCogDuration = TimeSpan.FromSeconds(7);
    private const float PryCogDurationSeconds = 8f;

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

        if (HasComp<IntegrationCogApcComponent>(ent.Owner) && _tool.HasQuality(used, PryingQuality))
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

        // Этап 1 (apc.dm:753-767): если крышка ЛКП закрыта — сначала взламываем/открываем крышку за 4с.
        if (_panelQuery.TryGetComponent(ent.Owner, out var panel) && !panel.Open)
        {
            var openArgs = new DoAfterArgs(EntityManager, user, SliceCoverDuration, new OpenApcCoverCogDoAfterEvent(), ent.Owner, target: ent.Owner, used: used)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            };

            _audio.PlayPvs(SliceCoverSound, ent.Owner);
            _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-slicing-cover"), ent.Owner, user);
            return _doAfter.TryStartDoAfter(openArgs);
        }

        // Этап 2 (apc.dm:768-787): при открытой крышке вставляем шестерню внутрь за 7с.
        var installArgs = new DoAfterArgs(EntityManager, user, InstallCogDuration, new InstallIntegrationCogDoAfterEvent(), ent.Owner, target: ent.Owner, used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _audio.PlayPvs(ClickSound, ent.Owner);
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
            PryCogDurationSeconds,
            new[] { PryingQuality },
            new PryIntegrationCogDoAfterEvent());
    }

    private void OnPryCogDoAfter(Entity<ApcComponent> ent, ref PryIntegrationCogDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (!CanPryCog(ent, args.User, quiet: true) || args.Used == null ||
            !_tool.HasQuality(args.Used.Value, PryingQuality))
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

            var currentCharge = _battery.GetCharge((apcUid, battery));
            var chargeRatio = currentCharge / battery.MaxCharge;

            if (chargeRatio > cog.SiphonThreshold)
            {
                // Блокируем зарядку батареи ЛКП от сети, пока заряд выше порога (~25%), и активно тратим заряд.
                if (hasNetBattery)
                    netBattery!.CanCharge = false;

                if (rule != null)
                    _powerPulse.QueuePower(cog.PowerPerPulse);

                _battery.UseCharge((apcUid, battery), cog.EnergyDrain);

                if (cog.NextWhoosh == TimeSpan.Zero)
                    cog.NextWhoosh = curTime + TimeSpan.FromSeconds(_random.Next(60, 121));

                if (curTime >= cog.NextWhoosh)
                {
                    if (cog.WhooshSound != null)
                        _audio.PlayPvs(cog.WhooshSound, apcUid);

                    Spawn(cog.SteamEffectPrototype, apcXform.Coordinates);
                    cog.NextWhoosh = curTime + TimeSpan.FromSeconds(_random.Next(60, 121));
                }
            }
            else if (hasNetBattery)
            {
                // Ниже порога ~25% позволяем ЛКП немного подзарядиться, удерживая уровень около ~25%.
                netBattery!.CanCharge = true;
            }
        }
    }
}
