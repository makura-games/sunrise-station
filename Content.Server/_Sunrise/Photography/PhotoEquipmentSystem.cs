using Content.Shared.Hands.EntitySystems;
using Content.Shared.Body;
using Content.Shared.Hands.Components;
using Content.Shared._Sunrise.Photography;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoEquipmentSystem : EntitySystem
{
    [Dependency] private PhotoVisibilitySystem _visibility = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    internal bool TryCollect(List<SceneLayer> layers, int limit)
    {
        layers.Sort(static (left, right) =>
        {
            var a = left.Layer;
            var b = right.Layer;
            var order = right.Surface.CompareTo(left.Surface);
            if (order != 0)
                return order;
            var y = b.Position.Y.CompareTo(a.Position.Y);
            if (y != 0)
                return y;
            var x = a.Position.X.CompareTo(b.Position.X);
            if (x != 0)
                return x;
            var id = string.CompareOrdinal(a.Prototype, b.Prototype);
            if (id != 0)
                return id;
            var rotation = a.Rotation.CompareTo(b.Rotation);
            if (rotation != 0)
                return rotation;
            return left.Uid.CompareTo(right.Uid);
        });
        var roots = layers.Count;
        for (var i = 0; i < roots; i++)
        {
            var (pose, uid, _) = layers[i];
            if (pose.Prototype != MetaData(uid).EntityPrototype?.ID)
                continue;
            foreach (var (child, container) in VisibleContents(uid))
            {
                if (_visibility.VisiblePrototype(child) is not { } proto)
                    continue;

                layers.Add(new SceneLayer(new PhotoLayer(pose.Position, Prototype: proto,
                    ParentIndex: i, Container: container, Grid: pose.Grid), child, false));
                if (layers.Count > limit)
                    return false;
            }
        }

        return true;
    }

    private IEnumerable<(EntityUid, string)> VisibleContents(EntityUid uid)
    {
        if (HasComp<BodyComponent>(uid))
        {
            foreach (var organ in _body.EnumerateOrgans<VisualOrganComponent>(uid))
                yield return (organ.Owner, BodyComponent.ContainerID);
        }

        if (TryComp<InventoryComponent>(uid, out var inventory))
        {
            foreach (var slot in inventory.Slots)
            {
                if ((slot.SlotFlags & (SlotFlags.POCKET | SlotFlags.PREVENTEQUIP)) == 0 &&
                    _inventory.TryGetSlotEntity(uid, slot.Name, out var item) &&
                    _visibility.IsPublic(item.Value) && HasComp<ClothingComponent>(item.Value))
                    yield return (item.Value, slot.Name);
            }
        }

        if (!TryComp<HandsComponent>(uid, out var hands) || !hands.ShowInHands)
            yield break;

        foreach (var name in hands.Hands.Keys)
        {
            if (_hands.TryGetHeldItem((uid, hands), name, out var item, hideVirtualItems: true) &&
                _visibility.IsPublic(item.Value))
                yield return (item.Value, name);
        }
    }
}
