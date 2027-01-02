using Content.Shared.Actions;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Popups;
using Content.Shared.Synth.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Synth;

public sealed partial class SynthSystem : EntitySystem
{
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly SunriseHumanoidMarkingSystem _markingSystem = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SynthComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SynthComponent, SynthChangeScreenActionEvent>(OnChangeScreenAction);
        SubscribeLocalEvent<SynthComponent, SynthScreenPrototypeSelectedMessage>(OnScreenSelected);
    }

    private void OnMapInit(EntityUid uid, SynthComponent component, MapInitEvent args)
    {
        _actions.AddAction(uid, "SynthChangeScreen");
    }

    private void OnChangeScreenAction(EntityUid uid, SynthComponent component, SynthChangeScreenActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp<ActorComponent>(args.Performer, out var actor))
            return;

        _ui.TryOpenUi(uid, SynthScreenUiKey.Key, actor.PlayerSession);
        UpdateUi(uid);
        
        args.Handled = true;
    }

    private void OnScreenSelected(EntityUid uid, SynthComponent component, SynthScreenPrototypeSelectedMessage args)
    {
        // Меняем маркировку в слоте Snout (0 - индекс)
        if (!_markingSystem.SetMarkingId(uid, HumanoidVisualLayers.Snout, 0, args.SelectedId))
        {
            _markingSystem.AddMarking(uid, HumanoidVisualLayers.Snout, args.SelectedId, 0);
        }
    }

    private void UpdateUi(EntityUid uid)
    {
        var screensList = new List<string>();

        // Ищем все маркировки, которые подходят для расы Synth в категории Snout
        foreach (var proto in _proto.EnumeratePrototypes<MarkingPrototype>())
        {
            if (proto.MarkingCategory != MarkingCategories.Snout)
                continue;

            if (proto.SpeciesRestrictions == null || !proto.SpeciesRestrictions.Contains("IPC"))
                continue;

            screensList.Add(proto.ID);
        }

        _ui.SetUiState(uid, SynthScreenUiKey.Key, new SynthScreenBoundUserInterfaceState(screensList));
    }
}