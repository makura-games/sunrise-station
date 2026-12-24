using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Forensics.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Запоминает ДНК владельца и не пускает к управлению костюмом остальных.
/// </summary>
public sealed partial class DnaLockModsuitModuleSystem : EntitySystem
{
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private EntityQuery<DnaComponent> _dnaQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DnaLockModsuitModuleComponent, ModsuitWornEvent>(OnWorn);
        SubscribeLocalEvent<DnaLockModsuitModuleComponent, ModsuitOperateAttemptEvent>(OnOperateAttempt);
        SubscribeLocalEvent<DnaLockModsuitModuleComponent, ModsuitModuleUsedEvent>(OnUsed);
        SubscribeLocalEvent<DnaLockModsuitModuleComponent, EmpPulseEvent>(OnEmpPulse);
        SubscribeLocalEvent<DnaLockModsuitModuleComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<DnaLockModsuitModuleComponent, ModsuitModuleRelayedEvent<GotEmaggedEvent>>(OnSuitEmagged);
        SubscribeLocalEvent<DnaLockModsuitModuleComponent, ExaminedEvent>(OnExamined);
    }

    private void OnWorn(Entity<DnaLockModsuitModuleComponent> ent, ref ModsuitWornEvent args)
    {
        if (!ent.Comp.BindOnWear || GetDna(args.Wearer) is not { } dna)
            return;

        ent.Comp.BindOnWear = false;
        SetDna(ent, dna);
    }

    private void OnOperateAttempt(Entity<DnaLockModsuitModuleComponent> ent, ref ModsuitOperateAttemptEvent args)
    {
        if (ent.Comp.Dna == null || GetDna(args.User) == ent.Comp.Dna)
            return;

        args.Cancelled = true;
        args.Reason = "modsuit-dna-lock-denied";
    }

    private void OnUsed(Entity<DnaLockModsuitModuleComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        if (ent.Comp.Dna == null && GetDna(args.Wearer) == null)
        {
            _popup.PopupEntity(Loc.GetString("modsuit-dna-lock-no-dna"), args.Wearer, args.Wearer);
            return;
        }

        // Повторное применение снимает замок: сюда доходит только тот, чья ДНК подошла.
        SetDna(ent, ent.Comp.Dna == null ? GetDna(args.Wearer) : null);
        _audio.PlayPredicted(ent.Comp.Sound, args.Wearer, args.Wearer);

        var message = ent.Comp.Dna == null ? "modsuit-dna-lock-cleared" : "modsuit-dna-lock-stored";
        _popup.PopupEntity(Loc.GetString(message), args.Wearer, args.Wearer);
        args.Handled = true;
    }

    private void OnEmpPulse(Entity<DnaLockModsuitModuleComponent> ent, ref EmpPulseEvent args)
    {
        if (ent.Comp.Reinforced || ent.Comp.Dna == null)
            return;

        args.Affected = true;
        SetDna(ent, null);
    }

    private void OnEmagged(Entity<DnaLockModsuitModuleComponent> ent, ref GotEmaggedEvent args)
    {
        if (args.Handled
            || ent.Comp.Reinforced
            || ent.Comp.Dna == null
            || !_emag.CompareFlag(args.Type, EmagType.Access))
        {
            return;
        }

        SetDna(ent, null);
        args.Repeatable = true;
        args.Handled = true;
    }

    private void OnSuitEmagged(Entity<DnaLockModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<GotEmaggedEvent> args)
    {
        OnEmagged(ent, ref args.Args);
    }

    private void OnExamined(Entity<DnaLockModsuitModuleComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString(ent.Comp.Dna == null ? "modsuit-dna-lock-examine-open" : "modsuit-dna-lock-examine-locked"));
    }

    private void SetDna(Entity<DnaLockModsuitModuleComponent> ent, string? dna)
    {
        ent.Comp.Dna = dna;
        Dirty(ent);
    }

    private string? GetDna(EntityUid uid)
    {
        return _dnaQuery.TryComp(uid, out var dna) ? dna.DNA : null;
    }
}
