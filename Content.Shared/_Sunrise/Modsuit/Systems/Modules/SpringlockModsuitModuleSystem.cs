using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Chemistry;
using Content.Shared.Damage.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Расплата за быструю герметизацию: намокшие замки не дают снять костюм, а затем пронзают владельца.
/// </summary>
public sealed partial class SpringlockModsuitModuleSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private EntityQuery<SpringlockModsuitModuleComponent> _springlockQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpringlockModsuitModuleComponent, ModsuitModuleEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<SpringlockModsuitModuleComponent, ModsuitModuleDisabledEvent>(OnDisabled);
        SubscribeLocalEvent<SpringlockModsuitModuleComponent, ModsuitDeactivateAttemptEvent>(OnDeactivateAttempt);
        SubscribeLocalEvent<ModsuitSpringlockWearerComponent, ReactionEntityEvent>(OnReaction);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ModsuitSpringlockWearerComponent>();
        while (query.MoveNext(out var uid, out var wearer))
        {
            if (_springlockQuery.TryComp(wearer.Module, out var springlock) && springlock.SnapTime <= _timing.CurTime)
                Snap((wearer.Module, springlock), uid);
        }
    }

    private void OnEnabled(Entity<SpringlockModsuitModuleComponent> ent, ref ModsuitModuleEnabledEvent args)
    {
        var wearer = EnsureComp<ModsuitSpringlockWearerComponent>(args.Wearer);
        wearer.Module = ent;
        Dirty(args.Wearer, wearer);
    }

    private void OnDisabled(Entity<SpringlockModsuitModuleComponent> ent, ref ModsuitModuleDisabledEvent args)
    {
        RemComp<ModsuitSpringlockWearerComponent>(args.Wearer);
        SetSnapTime(ent, null);
    }

    private void OnDeactivateAttempt(Entity<SpringlockModsuitModuleComponent> ent, ref ModsuitDeactivateAttemptEvent args)
    {
        if (ent.Comp.SnapTime == null)
            return;

        args.Cancelled = true;
        args.Reason = "modsuit-springlock-jammed";
    }

    private void OnReaction(Entity<ModsuitSpringlockWearerComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch
            || !_springlockQuery.TryComp(ent.Comp.Module, out var springlock)
            || springlock.SnapTime != null
            || !_modsuit.TryGetModsuit(ent.Comp.Module, out var modsuit))
        {
            return;
        }

        SetSnapTime((ent.Comp.Module, springlock), _timing.CurTime + springlock.SnapDelay);
        PlaySound(springlock.WarningSound, modsuit.Value);
        _popup.PopupEntity(Loc.GetString("modsuit-springlock-warning"), ent, ent, PopupType.LargeCaution);
    }

    private void Snap(Entity<SpringlockModsuitModuleComponent> ent, EntityUid wearer)
    {
        SetSnapTime(ent, null);

        PlaySound(ent.Comp.SnapSound, wearer);
        _popup.PopupEntity(Loc.GetString("modsuit-springlock-snap"), wearer, wearer, PopupType.LargeCaution);
        _damageable.TryChangeDamage(wearer, ent.Comp.Damage, ignoreResistances: true);
    }

    private void PlaySound(SoundSpecifier? sound, EntityUid uid)
    {
        // Срыв замков предсказывают все, кто видит владельца, поэтому звук шлёт только сервер.
        if (_net.IsServer)
            _audio.PlayPvs(sound, uid);
    }

    private void SetSnapTime(Entity<SpringlockModsuitModuleComponent> ent, TimeSpan? time)
    {
        if (ent.Comp.SnapTime == time)
            return;

        ent.Comp.SnapTime = time;
        Dirty(ent);
    }
}
