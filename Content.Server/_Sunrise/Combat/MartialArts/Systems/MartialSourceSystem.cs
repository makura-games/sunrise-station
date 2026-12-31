using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared.Implants;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Roles;
using Robust.Shared.Containers;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialSourceSystem : EntitySystem
{
    [Dependency] private MartialGrantSystem _grants = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseGrantMartialArtComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SunriseGrantMartialArtComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SunriseGrantMartialArtComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<SunriseGrantMartialArtComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<SunriseGrantMartialArtComponent, ImplantImplantedEvent>(OnImplanted);
        SubscribeLocalEvent<SunriseGrantMartialArtComponent, ImplantRemovedEvent>(OnImplantRemoved);
        SubscribeLocalEvent<RoleAddedEvent>(OnRoleAdded);
        SubscribeLocalEvent<SunriseGrantMartialArtComponent, EntGotRemovedFromContainerMessage>(OnRoleRemoved);
        SubscribeLocalEvent<MindContainerComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<MindContainerComponent, MindRemovedMessage>(OnMindRemoved);
    }

    private void OnStartup(Entity<SunriseGrantMartialArtComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.GrantMode == MartialGrantMode.Body)
            _grants.TryGrant(ent.Owner, ent);
    }

    private void OnShutdown(Entity<SunriseGrantMartialArtComponent> ent, ref ComponentShutdown args)
        => _grants.Revoke(ent);

    private void OnEquipped(Entity<SunriseGrantMartialArtComponent> ent, ref GotEquippedEvent args)
    {
        if (ent.Comp.GrantMode == MartialGrantMode.Equipped &&
            (ent.Comp.Slots.Count == 0 || ent.Comp.Slots.Contains(args.Slot)))
            _grants.TryGrant(args.EquipTarget, ent, args.Slot);
    }

    private void OnUnequipped(Entity<SunriseGrantMartialArtComponent> ent, ref GotUnequippedEvent args)
    {
        if (ent.Comp.GrantMode == MartialGrantMode.Equipped && ent.Comp.Recipient == args.EquipTarget)
            _grants.Revoke(ent);
    }

    private void OnImplanted(Entity<SunriseGrantMartialArtComponent> ent, ref ImplantImplantedEvent args)
    {
        if (ent.Comp.GrantMode == MartialGrantMode.Implant)
            _grants.TryGrant(args.Implanted, ent);
    }

    private void OnImplantRemoved(Entity<SunriseGrantMartialArtComponent> ent, ref ImplantRemovedEvent args)
    {
        if (ent.Comp.GrantMode == MartialGrantMode.Implant && ent.Comp.Recipient == args.Implanted)
            _grants.Revoke(ent);
    }

    private void OnRoleAdded(RoleAddedEvent args)
    {
        if (args.Mind.OwnedEntity is { } body)
            UpdateRoles(args.Mind, body, true);
    }

    private void OnRoleRemoved(Entity<SunriseGrantMartialArtComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (ent.Comp.GrantMode == MartialGrantMode.Role && args.Container.ID == MindComponent.MindRoleContainerId)
            _grants.Revoke(ent);
    }

    private void OnMindAdded(Entity<MindContainerComponent> ent, ref MindAddedMessage args)
        => UpdateRoles(args.Mind.Comp, ent.Owner, true);

    private void OnMindRemoved(Entity<MindContainerComponent> ent, ref MindRemovedMessage args)
        => UpdateRoles(args.Mind.Comp, ent.Owner, false);

    private void UpdateRoles(MindComponent mind, EntityUid body, bool added)
    {
        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (!TryComp<SunriseGrantMartialArtComponent>(role, out var source)
                || source.GrantMode != MartialGrantMode.Role)
                continue;

            if (added)
                _grants.TryGrant(body, (role, source));
            else if (source.Recipient == body)
                _grants.Revoke((role, source));
        }
    }
}
