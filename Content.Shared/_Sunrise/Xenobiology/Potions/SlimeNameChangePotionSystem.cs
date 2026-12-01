using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.NameModifier.Components;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeNameChangePotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private MetaDataSystem _metaDataSystem = default!;
    [Dependency] private SharedPopupSystem _sharedPopupSystem = default!;
    [Dependency] private IConfigurationManager _cfgManager = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeNameChangePotionComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<SlimeNameChangePotionComponent, SlimeNameChangePotionNewNameChangedMessage>(OnSlimePotionNameChanged);
    }
    
    private void OnAfterInteract(Entity<SlimeNameChangePotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryDo(ent, args.Target.Value, args.User))
            PredictedQueueDel(args.Used);
    }

    private bool TryDo(Entity<SlimeNameChangePotionComponent> potion, EntityUid target, EntityUid user)
    {
        if (string.IsNullOrWhiteSpace(potion.Comp.AssignedName) || !CanDo(target))
            return false;

        var oldName = MetaData(target).EntityName;
        Do(potion, target);
        var newName = MetaData(target).EntityName;
        if (user != target)
            _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-name-potion-renamed-other", ("old-name", oldName), ("new-name", newName)), user, user);
        _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-name-potion-renamed-self", ("name", newName)), target, target);
        return true;
    }

    private bool CanDo(EntityUid target) => _entityManager.HasComponent<MindContainerComponent>(target);

    private void Do(Entity<SlimeNameChangePotionComponent> potion, EntityUid target) =>
        _metaDataSystem.SetEntityName(target, potion.Comp.AssignedName);

    private void OnSlimePotionNameChanged(EntityUid uid, SlimeNameChangePotionComponent slimeSentiencePotionComponent, SlimeNameChangePotionNewNameChangedMessage args)
    {
        var maxNameLength = Math.Max(0, _cfgManager.GetCVar(CCVars.MaxNameLength));
        slimeSentiencePotionComponent.AssignedName = args.NewName.Length > maxNameLength
            ? args.NewName[..maxNameLength].Trim()
            : args.NewName.Trim();
        Dirty(uid, slimeSentiencePotionComponent);
    }
}

[Serializable, NetSerializable]
public enum SlimeNameChangePotionUiKey
{
    Key,
}

[Serializable, NetSerializable]
public sealed class SlimeNameChangePotionNewNameChangedMessage(string newName) : BoundUserInterfaceMessage
{
    public string NewName { get; } = newName;
}

