using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Emoting;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Speech;
using Content.Shared.Throwing;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Блокирует движение, речь и любые действия у сущностей, обращённых в латунную статую (<see cref="ClockworkBrassPetrifiedComponent"/>).
/// </summary>
public abstract partial class ClockworkBrassPetrifiedSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, SpeakAttemptEvent>(OnSpeakAttempt);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, EmoteAttemptEvent>(OnEmoteAttempt);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, UseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, PickupAttemptEvent>(OnPickupAttempt);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, ThrowAttemptEvent>(OnThrowAttempt);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, AttackAttemptEvent>(OnAttackAttempt);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, ChangeDirectionAttemptEvent>(OnChangeDirectionAttempt);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<ClockworkBrassPetrifiedComponent, ExaminedEvent>(OnExamined);
    }

    protected virtual void OnStartup(Entity<ClockworkBrassPetrifiedComponent> ent, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(ent.Owner);
    }

    protected virtual void OnShutdown(Entity<ClockworkBrassPetrifiedComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
            _blocker.UpdateCanMove(ent.Owner);
    }

    private static void OnUpdateCanMove(Entity<ClockworkBrassPetrifiedComponent> ent, ref UpdateCanMoveEvent args)
    {
        args.Cancel();
    }

    private static void OnSpeakAttempt(Entity<ClockworkBrassPetrifiedComponent> ent, ref SpeakAttemptEvent args)
    {
        args.Cancel();
    }

    private static void OnEmoteAttempt(Entity<ClockworkBrassPetrifiedComponent> ent, ref EmoteAttemptEvent args)
    {
        args.Cancel();
    }

    private static void OnUseAttempt(Entity<ClockworkBrassPetrifiedComponent> ent, ref UseAttemptEvent args)
    {
        args.Cancel();
    }

    private static void OnPickupAttempt(Entity<ClockworkBrassPetrifiedComponent> ent, ref PickupAttemptEvent args)
    {
        args.Cancel();
    }

    private static void OnThrowAttempt(Entity<ClockworkBrassPetrifiedComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
    }

    private static void OnAttackAttempt(Entity<ClockworkBrassPetrifiedComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private static void OnChangeDirectionAttempt(Entity<ClockworkBrassPetrifiedComponent> ent, ref ChangeDirectionAttemptEvent args)
    {
        args.Cancel();
    }

    private static void OnInteractionAttempt(Entity<ClockworkBrassPetrifiedComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnExamined(Entity<ClockworkBrassPetrifiedComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("clockwork-brass-petrified-examine"));
    }
}
