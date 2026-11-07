using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Wires;
using Robust.Server.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Handles integration cogs on APCs: installation, prying with crowbar, and siphoning station power.
/// </summary>
public sealed partial class IntegrationCogSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private ClockworkCultistSystem _cultistSystem = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<BatteryComponent> _batteryQuery = default!;
    [Dependency] private EntityQuery<WiresPanelComponent> _panelQuery = default!;

    private static readonly ProtoId<ToolQualityPrototype> PryingQuality = "Prying";
    private float _updateTimer = 0f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ApcComponent, InteractUsingEvent>(OnApcInteractUsing);
        SubscribeLocalEvent<ApcComponent, InstallIntegrationCogDoAfterEvent>(OnInstallCogDoAfter);
        SubscribeLocalEvent<ApcComponent, PryIntegrationCogDoAfterEvent>(OnPryCogDoAfter);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _updateTimer += frameTime;
        if (_updateTimer < 1.0f)
            return;

        _updateTimer = 0f;

        var rule = _ruleSystem.GetRule();
        if (rule == null)
            return;

        var curTime = _timing.CurTime;
        var cogQuery = EntityQueryEnumerator<IntegrationCogApcComponent, TransformComponent, ApcComponent>();
        while (cogQuery.MoveNext(out var apcUid, out var cog, out var apcXform, out _))
        {
            if (curTime < cog.NextPulse)
                continue;

            cog.NextPulse = curTime + cog.PulseInterval;

            if (!_batteryQuery.TryGetComponent(apcUid, out var battery) || battery.MaxCharge <= 0)
                continue;

            var currentCharge = _battery.GetCharge((apcUid, battery));
            var chargeRatio = currentCharge / battery.MaxCharge;

            if (chargeRatio > cog.SiphonThreshold)
            {
                _ruleSystem.AdjustClockworkPower(cog.PowerPerPulse, rule);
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
        }
    }

    private void OnApcInteractUsing(Entity<ApcComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        var used = args.Used;

        if (TryComp<IntegrationCogApcComponent>(used, out _) || Prototype(used)?.ID == "SunriseIntegrationCog")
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

        var doAfterArgs = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(3), new InstallIntegrationCogDoAfterEvent(), ent.Owner, target: ent.Owner, used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-installing"), ent.Owner, user);
        _doAfter.TryStartDoAfter(doAfterArgs);
        return true;
    }

    private void OnInstallCogDoAfter(Entity<ApcComponent> ent, ref InstallIntegrationCogDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (HasComp<IntegrationCogApcComponent>(ent.Owner))
            return;

        if (args.Used != null)
            QueueDel(args.Used.Value);

        var cog = EnsureComp<IntegrationCogApcComponent>(ent.Owner);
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

        if (!_panelQuery.TryGetComponent(ent.Owner, out var panel) || !panel.Open)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-panel-closed"), ent.Owner, user, PopupType.SmallCaution);
            return false;
        }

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
            4f,
            new[] { PryingQuality },
            new PryIntegrationCogDoAfterEvent());
    }

    private void OnPryCogDoAfter(Entity<ApcComponent> ent, ref PryIntegrationCogDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (!TryComp<IntegrationCogApcComponent>(ent.Owner, out var cog))
            return;

        var cogProto = cog.CogItemPrototype;
        var prySound = cog.PrySound;

        RemComp<IntegrationCogApcComponent>(ent.Owner);
        Spawn(cogProto, _xformQuery.GetComponent(ent.Owner).Coordinates);
        if (prySound != null)
            _audio.PlayPvs(prySound, ent.Owner);

        _popup.PopupEntity(Loc.GetString("clockwork-integration-cog-pried"), ent.Owner, args.User);
    }
}
