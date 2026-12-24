using Content.Shared._Sunrise.Xenobiology;
using Content.Shared.Chemistry.Components;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Xenobiology;

public sealed partial class XenobiologyCannonSystem : EntitySystem
{
    private static readonly HashSet<string> FoodPrototypes =
    [
        "MobMonkey", "MobKobold", "MobCow", "MobGoat", "MobMothroach", "MobMoproach",
        "MobMouse", "MobCockroach", "MobCarp", "MobTick", "MobAbomination", "MobPig",
        "MobChicken", "MobInferiorVulpkanin", "MobFelinidRandomization", "MobBasePirateMonkey",
    ];

    private const int Capacity = 5;
    private const string AmmoContainer = "storagebase";
    private static readonly ProtoId<TagPrototype> XenobiologyFoodTag = "XenobiologyFood";

    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tag = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenobiologyCannonComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<XenobiologyCannonComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<XenobiologyCannonComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerbs);
        SubscribeLocalEvent<XenobiologyCannonComponent, ShotAttemptedEvent>(OnShotAttempted);
        SubscribeLocalEvent<XenobiologyCannonComponent, AttemptShootEvent>(OnAttemptShoot);
        SubscribeLocalEvent<XenobiologyCannonComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<XenobiologyCannonComponent, EntInsertedIntoContainerMessage>(OnContainerChanged);
        SubscribeLocalEvent<XenobiologyCannonComponent, EntRemovedFromContainerMessage>(OnContainerChanged);
        SubscribeLocalEvent<RehydratableComponent, GotRehydratedEvent>(OnGotRehydrated);
    }

    private void OnInit(Entity<XenobiologyCannonComponent> cannon, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(cannon.Owner, AmmoContainer);
        if (TryComp(cannon.Owner, out AppearanceComponent? appearance))
        {
            _appearance.SetData(cannon.Owner, StackVisuals.Actual, 0, appearance);
            _appearance.SetData(cannon.Owner, StackVisuals.MaxCount, Capacity, appearance);
        }
    }

    private void OnGotRehydrated(Entity<RehydratableComponent> entity, ref GotRehydratedEvent args)
    {
        if (HasComp<Content.Shared.Mobs.Components.MobStateComponent>(args.Target))
            _tag.AddTag(args.Target, XenobiologyFoodTag);
    }

    private void OnAfterInteract(Entity<XenobiologyCannonComponent> cannon, ref AfterInteractEvent args)
    {
        if (cannon.Comp.Discharging || args.Handled || !args.CanReach || args.Target is not { } target ||
            (!HasComp<SlimeComponent>(target) && !_tag.HasTag(target, XenobiologyFoodTag) &&
             !FoodPrototypes.Contains(MetaData(target).EntityPrototype?.ID ?? string.Empty)) ||
            !_container.TryGetContainer(cannon.Owner, AmmoContainer, out var storage))
            return;

        args.Handled = true;
        if (storage.ContainedEntities.Count >= Capacity)
        {
            _popup.PopupEntity(Loc.GetString("xenobiology-cannon-full"), cannon.Owner, args.User);
            return;
        }

        if (!_container.Insert(target, storage))
        {
            _popup.PopupEntity(Loc.GetString("xenobiology-cannon-load-failed"), cannon.Owner, args.User);
            return;
        }

        _tag.AddTag(target, XenobiologyFoodTag);
        _popup.PopupEntity(Loc.GetString("xenobiology-cannon-captured"), cannon.Owner, args.User);
    }

    private void OnGetAltVerbs(EntityUid uid, XenobiologyCannonComponent component, GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("xenobiology-cannon-toggle-mode"),
            Act = () =>
            {
                component.Discharging = !component.Discharging;
                var mode = component.Discharging
                    ? "xenobiology-cannon-mode-discharge"
                    : "xenobiology-cannon-mode-absorb";
                _popup.PopupEntity(Loc.GetString(mode), uid, args.User);
            }
        });
    }

    private void OnShotAttempted(Entity<XenobiologyCannonComponent> cannon, ref ShotAttemptedEvent args)
    {
        if (!cannon.Comp.Discharging)
            args.Cancel();
    }

    private void OnAttemptShoot(Entity<XenobiologyCannonComponent> cannon, ref AttemptShootEvent args)
    {
        args.ThrowItems = true;
    }

    private void OnContainerChanged(EntityUid uid, XenobiologyCannonComponent component, ContainerModifiedMessage args)
    {
        if (args.Container.ID != AmmoContainer || !TryComp(uid, out AppearanceComponent? appearance))
            return;

        _appearance.SetData(uid, StackVisuals.Actual, args.Container.ContainedEntities.Count, appearance);
    }

    private void OnExamined(Entity<XenobiologyCannonComponent> cannon, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !_container.TryGetContainer(cannon.Owner, AmmoContainer, out var storage))
            return;

        var mode = cannon.Comp.Discharging
            ? "xenobiology-cannon-mode-discharge"
            : "xenobiology-cannon-mode-absorb";
        args.PushMarkup(Loc.GetString("xenobiology-cannon-examine",
            ("count", storage.ContainedEntities.Count),
            ("capacity", Capacity),
            ("mode", Loc.GetString(mode))));
    }
}
