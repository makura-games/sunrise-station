using Content.Shared._Sunrise.HealingCores;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Medical.Healing;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;

namespace Content.Server._Sunrise.HealingCores;

/// <summary>
/// Лечащие органы: теряют силу, когда загнивают, и сохраняют её навсегда, если их вовремя закрепить.
/// </summary>
public sealed partial class HealingCoreSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HealingCoreComponent, BeginRottingEvent>(OnBeginRotting);
        SubscribeLocalEvent<HealingCoreComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<HealingCoreComponent, ExaminedEvent>(OnExamined);
    }

    private void OnBeginRotting(Entity<HealingCoreComponent> ent, ref BeginRottingEvent args)
    {
        RemComp<HealingComponent>(ent);
        _appearance.SetData(ent, HealingCoreVisuals.State, HealingCoreState.Decayed);
    }

    private void OnInteractUsing(Entity<HealingCoreComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<HealingCoreStabilizerComponent>(args.Used, out var stabilizer))
            return;

        args.Handled = true;

        if (HasComp<RottingComponent>(ent))
        {
            _popup.PopupEntity(Loc.GetString("sunrise-healing-cores-too-late"), ent, args.User);
            return;
        }

        if (IsStable(ent))
        {
            _popup.PopupEntity(Loc.GetString("sunrise-healing-cores-already-stable"), ent, args.User);
            return;
        }

        RemComp<PerishableComponent>(ent);
        _appearance.SetData(ent, HealingCoreVisuals.State, HealingCoreState.Stable);

        _audio.PlayPvs(stabilizer.Sound, ent);
        _popup.PopupEntity(Loc.GetString("sunrise-healing-cores-stabilized"), ent, args.User);
        QueueDel(args.Used);
    }

    private void OnExamined(Entity<HealingCoreComponent> ent, ref ExaminedEvent args)
    {
        // О свежести и порче рассказывает сама система гниения.
        if (IsStable(ent))
            args.PushMarkup(Loc.GetString("sunrise-healing-cores-examine-stable"));
    }

    private bool IsStable(EntityUid uid)
    {
        return !HasComp<PerishableComponent>(uid);
    }
}
