using Content.Server._Sunrise.Missions.Components;
using Content.Shared._Sunrise.Missions;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions.Targets;

/// <summary>
/// Настройка целей на месте: инструментом или рукой.
/// </summary>
public sealed partial class MissionTargetActivatedSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private StationMissionSystem _missions = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MissionTargetActivatedComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<MissionTargetActivatedComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<MissionTargetActivatedComponent, MissionTargetActivateDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<MissionTargetActivatedComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInteractUsing(Entity<MissionTargetActivatedComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Activated || ent.Comp.Tool is not { } tool)
            return;

        args.Handled = _tool.UseTool(args.Used,
            args.User,
            ent,
            ent.Comp.Delay,
            new[] { tool },
            new MissionTargetActivateDoAfterEvent(),
            out var id);
        ShowWork(ent, id);
    }

    private void OnInteractHand(Entity<MissionTargetActivatedComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Activated || ent.Comp.Tool != null)
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager,
                args.User,
                ent.Comp.Delay,
                new MissionTargetActivateDoAfterEvent(),
                ent,
                ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            },
            out var id);
        ShowWork(ent, id);
    }

    private void OnDoAfter(Entity<MissionTargetActivatedComponent> ent, ref MissionTargetActivateDoAfterEvent args)
    {
        // Настраивать могли вдвоём, и другой уже закончил.
        if (args.Handled || ent.Comp.Activated)
            return;

        args.Handled = true;

        if (args.Cancelled)
        {
            SetState(ent, MissionTargetState.Idle);
            return;
        }

        ent.Comp.Activated = true;
        SetState(ent, MissionTargetState.Done);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _missions.CompleteTarget(ent);
    }

    private void OnExamined(Entity<MissionTargetActivatedComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Activated)
            args.PushMarkup(Loc.GetString("sunrise-missions-target-activated"));
        else if (ent.Comp.Tool is { } tool)
            args.PushMarkup(Loc.GetString("sunrise-missions-target-needs-tool", ("tool", GetToolName(tool))));
        else
            args.PushMarkup(Loc.GetString("sunrise-missions-target-needs-hand"));
    }

    private void ShowWork(EntityUid uid, DoAfterId? id)
    {
        // Второй щелчок по той же цели только прерывает начатое.
        if (_doAfter.IsRunning(id))
            SetState(uid, MissionTargetState.Working);
    }

    private void SetState(EntityUid uid, MissionTargetState state)
    {
        _appearance.SetData(uid, MissionTargetVisuals.State, state);
    }

    private string GetToolName(ProtoId<ToolQualityPrototype> tool)
    {
        return Loc.GetString(ProtoMan.Index(tool).ToolName).ToLowerInvariant();
    }
}
