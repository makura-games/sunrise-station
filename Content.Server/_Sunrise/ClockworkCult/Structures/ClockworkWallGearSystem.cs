using Content.Server.Stack;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// SunriseWallGear.
/// </summary>
public sealed partial class ClockworkWallGearSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedToolSystem _toolSystem = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<StackComponent> _stackQuery = default!;

    private static readonly ProtoId<ToolQualityPrototype> WeldingQuality = "Welding";
    private static readonly ProtoId<ToolQualityPrototype> AnchoringQuality = "Anchoring";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkWallGearComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ClockworkWallGearComponent, DisassembleWallGearDoAfterEvent>(OnDisassembleDoAfter);
    }

    private void OnInteractUsing(Entity<ClockworkWallGearComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_stackQuery.TryGetComponent(args.Used, out var stack) && stack.StackTypeId == "Brass")
        {
            if (TryBuildWallWithBrass(ent, (args.Used, stack), args.User))
            {
                args.Handled = true;
                return;
            }
        }

        if (_toolSystem.HasQuality(args.Used, WeldingQuality))
        {
            if (TryStartDisassemble(ent, args.Used, args.User))
            {
                args.Handled = true;
                return;
            }
        }

        if (_toolSystem.HasQuality(args.Used, AnchoringQuality))
        {
            if (TryToggleAnchorWithWrench(ent, args.Used, args.User))
            {
                args.Handled = true;
                return;
            }
        }
    }

    public bool TryBuildWallWithBrass(Entity<ClockworkWallGearComponent> ent, Entity<StackComponent> brass, EntityUid user)
    {
        if (!_stack.TryUse(brass.AsNullable(), 1))
        {
            _popup.PopupEntity(Loc.GetString("clockwork-wall-gear-need-brass"), ent.Owner, user);
            return false;
        }

        var xform = _xformQuery.GetComponent(ent.Owner);
        var coords = xform.Coordinates;

        if (xform.Anchored)
        {
            Spawn(ent.Comp.SolidWallPrototype, coords);
            _popup.PopupCoordinates(Loc.GetString("clockwork-wall-gear-build-wall"), coords, user);
        }
        else
        {
            Spawn(ent.Comp.FalseWallPrototype, coords);
            _popup.PopupCoordinates(Loc.GetString("clockwork-wall-gear-build-falsewall"), coords, user);
        }

        _audio.PlayPvs(new SoundPathSpecifier("/Audio/Machines/deconstruct.ogg"), coords);
        QueueDel(ent.Owner);
        return true;
    }

    public bool TryToggleAnchorWithWrench(Entity<ClockworkWallGearComponent> ent, EntityUid tool, EntityUid user)
    {
        var xform = _xformQuery.GetComponent(ent.Owner);
        if (xform.Anchored)
        {
            _transform.Unanchor(ent.Owner, xform);
            _audio.PlayPvs(new SoundPathSpecifier("/Audio/Items/deconstruct.ogg"), ent.Owner);
            _popup.PopupEntity(Loc.GetString("clockwork-structure-unanchored", ("structure", ent.Owner)), ent.Owner, user);
        }
        else
        {
            if (_transform.AnchorEntity((ent.Owner, xform)))
            {
                _audio.PlayPvs(new SoundPathSpecifier("/Audio/Items/deconstruct.ogg"), ent.Owner);
                _popup.PopupEntity(Loc.GetString("clockwork-structure-anchored", ("structure", ent.Owner)), ent.Owner, user);
            }
            else
            {
                _popup.PopupEntity(Loc.GetString("clockwork-structure-anchor-failed", ("structure", ent.Owner)), ent.Owner, user, PopupType.SmallCaution);
                return false;
            }
        }

        return true;
    }

    public bool TryStartDisassemble(Entity<ClockworkWallGearComponent> ent, EntityUid tool, EntityUid user)
    {
        return _toolSystem.UseTool(
            tool,
            user,
            ent.Owner,
            (float)ent.Comp.DisassembleTime.TotalSeconds,
            new ProtoId<ToolQualityPrototype>[] { WeldingQuality },
            new DisassembleWallGearDoAfterEvent(),
            fuel: 1f);
    }

    private void OnDisassembleDoAfter(Entity<ClockworkWallGearComponent> ent, ref DisassembleWallGearDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        var coords = _xformQuery.GetComponent(ent.Owner).Coordinates;
        Spawn(ent.Comp.DisassembleResultPrototype, coords);
        _audio.PlayPvs(new SoundPathSpecifier("/Audio/Items/welder.ogg"), coords);
        _popup.PopupCoordinates(Loc.GetString("clockwork-wall-gear-disassembled"), coords, args.User);
        QueueDel(ent.Owner);
    }
}
