using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.CombatMode;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialTeachingSystem : EntitySystem
{
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedMartialPrototypeSystem _styles = default!;
    [Dependency] private MartialGrantSystem _grant = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseTeachMartialArtComponent, UseInHandEvent>(OnRead);
        SubscribeLocalEvent<SunriseTeachMartialArtComponent, MartialStudyDoAfterEvent>(OnStudied);
        SubscribeLocalEvent<SunriseTeachMartialArtComponent, EntityUnpausedEvent>(OnBookUnpaused);
        SubscribeLocalEvent<SunriseTeachMartialArtComponent, ComponentShutdown>(OnBookShutdown);
        SubscribeLocalEvent<MartialReaderComponent, ComponentShutdown>(OnReaderShutdown);
        SubscribeLocalEvent<MartialReaderComponent, EntityUnpausedEvent>(OnReaderUnpaused);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnProgressPrototypesReloaded, after: [typeof(SharedMartialPrototypeSystem)]);
    }

    private void OnRead(Entity<SunriseTeachMartialArtComponent> book, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryStudy(book, args.User, false);
    }

    private void OnStudied(Entity<SunriseTeachMartialArtComponent> book, ref MartialStudyDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TryStudy(book, args.User, true);
    }

    private void TryStudy(Entity<SunriseTeachMartialArtComponent> book, EntityUid user, bool completed)
    {
        if (!CanStudy(book, user, out var reason))
        {
            if (reason != null)
                _popup.PopupEntity(Loc.GetString(reason), user, user);
            return;
        }

        if (completed)
        {
            DoStudy(book, user);
            return;
        }

        var args = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(book.Comp.DoAfter),
            new MartialStudyDoAfterEvent(), book.Owner, used: book.Owner)
        {
            NeedHand = true,
            BreakOnMove = book.Comp.InterruptOnMove,
            BreakOnDamage = book.Comp.InterruptOnDamage,
            CancelDuplicate = false,
        };
        _doAfter.TryStartDoAfter(args);
    }

    private bool CanStudy(Entity<SunriseTeachMartialArtComponent> book, EntityUid user, out string? reason)
    {
        reason = null;
        if (book.Comp.Uses <= 0 || EntityManager.IsQueuedForDeletion(book.Owner) || !_mobs.IsAlive(user)
            || !_hands.IsHolding(user, book.Owner, out _))
            return false;

        if (GetProgress(book, user).ReadyAt > _timing.CurTime)
        {
            reason = "sunrise-martial-wait";
            return false;
        }

        if (!_styles.TryGetArt(book.Comp.Style, out var style))
            return false;

        if (!_grant.CanGrant(user, book.Comp.Style, book.Comp.Restricted, book.Comp.UpgradePolicy))
        {
            reason = "sunrise-martial-conflict";
            return false;
        }

        if (!MeetsConditions(user, book.Comp.Conditions) ||
            !MeetsConditions(user, style.LearnConditions))
        {
            reason = "sunrise-martial-conditions";
            return false;
        }

        return true;
    }

    private bool MeetsConditions(EntityUid user, MartialLearnCondition[] conditions)
    {
        foreach (var condition in conditions)
        {
            var met = condition switch
            {
                MartialLearnCondition.Standing => !_standing.IsDown(user),
                MartialLearnCondition.FreeHand => _hands.TryGetEmptyHand(user, out _),
                MartialLearnCondition.OutOfCombat => !_combat.IsInCombatMode(user),
                _ => false,
            };
            if (!met)
                return false;
        }
        return true;
    }

    private void DoStudy(Entity<SunriseTeachMartialArtComponent> book, EntityUid user)
    {
        var progress = GetProgress(book, user);
        var steps = progress.Steps + 1;
        if (steps < book.Comp.LearningSteps)
        {
            var delay = _random.Next(book.Comp.StepDelayMin, book.Comp.StepDelayMax + 1);
            SaveProgress(book, user, new(steps, _timing.CurTime + TimeSpan.FromSeconds(delay)));
            _popup.PopupEntity(Loc.GetString("sunrise-martial-progress", ("step", steps),
                ("total", book.Comp.LearningSteps), ("delay", delay)), user, user);
            return;
        }

        // Резервируем использование до вызова обработчиков выдачи, в том числе при отложенном удалении книги.
        ClearProgress(book, user);
        if (book.Comp.ConsumeOnSuccess)
            book.Comp.Uses--;

        ClearPersonalProgress(user, book.Comp.Style, book.Comp.Restricted);
        _grant.GrantPermanent(user, book.Comp.Style, book.Comp.Restricted);
        if (book.Comp.Popup is { } popup)
        {
            var style = _styles.Catalog.Arts[book.Comp.Style];
            _popup.PopupEntity(Loc.GetString(popup, ("style", Loc.GetString(style.Name))), user, user);
        }
        if (book.Comp.SuccessSound != null)
            _audio.PlayPvs(book.Comp.SuccessSound, user);

        if (book.Comp.Uses > 0)
            return;
        if (book.Comp.Remains is { } remains)
            SpawnAtPosition(remains, Transform(user).Coordinates);
        QueueDel(book.Owner);
    }
}

