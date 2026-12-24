using Content.Shared._Sunrise.Encounters;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Audio.Systems;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Вызывает боссов прикосновением и следит, чем кончился бой.
/// </summary>
public sealed partial class BossSummonSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private VehicleSystem _vehicle = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BossSummonComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<BossSummonComponent, BossSummonDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<SummonedBossComponent, BossDefeatedEvent>(OnBossDefeated);
        SubscribeLocalEvent<SummonedBossComponent, BossFightResetEvent>(OnBossFightReset);
        SubscribeLocalEvent<SummonedBossComponent, ComponentShutdown>(OnBossShutdown);
    }

    private void OnInteractHand(Entity<BossSummonComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        var player = _vehicle.GetOperatorOrSelf(args.User);
        if (ent.Comp.Summoned != null)
        {
            _popup.PopupEntity(Loc.GetString("sunrise-encounters-summon-active"), ent, player);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.Delay, new BossSummonDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString("sunrise-encounters-summon-start"), ent, player, PopupType.MediumCaution);
    }

    private void OnDoAfter(Entity<BossSummonComponent> ent, ref BossSummonDoAfterEvent args)
    {
        // Вещи могут коснуться двое сразу, а босс в ней один.
        if (args.Cancelled || args.Handled || ent.Comp.Summoned != null)
            return;

        args.Handled = true;

        var boss = Spawn(ent.Comp.Boss, Transform(ent).Coordinates);
        AddComp<SummonedBossComponent>(boss).Source = ent;

        ent.Comp.Summoned = boss;
        _appearance.SetData(ent, BossSummonVisuals.Active, true);
        _audio.PlayPvs(ent.Comp.Sound, ent);
    }

    private void OnBossDefeated(Entity<SummonedBossComponent> ent, ref BossDefeatedEvent args)
    {
        var source = ent.Comp.Source;
        if (TerminatingOrDeleted(source) || !TryComp<BossSummonComponent>(source, out var summon))
            return;

        if (summon.Remains is { } remains)
            SpawnAtPosition(remains, Transform(source).Coordinates);

        QueueDel(source);
    }

    private void OnBossFightReset(Entity<SummonedBossComponent> ent, ref BossFightResetEvent args)
    {
        QueueDel(ent);
    }

    private void OnBossShutdown(Entity<SummonedBossComponent> ent, ref ComponentShutdown args)
    {
        var source = ent.Comp.Source;
        if (TerminatingOrDeleted(source) || !TryComp<BossSummonComponent>(source, out var summon))
            return;

        summon.Summoned = null;
        _appearance.SetData(source, BossSummonVisuals.Active, false);
    }
}
