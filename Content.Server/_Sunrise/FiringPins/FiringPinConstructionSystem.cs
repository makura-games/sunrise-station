using System.Linq;
using Content.Server.Construction;
using Content.Shared._Sunrise.FiringPins;
using Content.Shared.Containers;
using Robust.Shared.Containers;

namespace Content.Server._Sunrise.FiringPins;

/// <summary>
/// Переносит установленные ударники при замене сущности графом конструкции.
/// </summary>
public sealed partial class FiringPinConstructionSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    private readonly Dictionary<EntityUid, List<EntityUid>> _pendingPins = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ConstructionChangeEntityEvent>(OnConstructionChange);
        SubscribeLocalEvent<FiringPinHolderComponent, AfterConstructionChangeEntityEvent>(OnAfterConstructionChange);
    }

    private void OnConstructionChange(ConstructionChangeEntityEvent args)
    {
        var target = args.New;
        var pins = new List<EntityUid>();
        FiringPinHolderComponent? sourceSettings = null;

        if (TryComp<FiringPinHolderComponent>(args.Old, out var oldHolder))
        {
            sourceSettings = oldHolder;
            CollectPins(oldHolder, pins);
        }

        // Пистолет может быть материалом внутри комплекта, а не самой заменяемой сущностью.
        if (TryComp<ContainerManagerComponent>(target, out var targetContainers))
        {
            foreach (var container in targetContainers.Containers.Values)
            {
                foreach (var contained in container.ContainedEntities.ToArray())
                {
                    CollectNestedPins(contained, pins, ref sourceSettings);
                }
            }
        }

        var targetHasPin = _container.TryGetContainer(target, FiringPinHolderComponent.PinContainerName, out var targetPinContainer)
                           && targetPinContainer.ContainedEntities.Count > 0;

        if (pins.Count == 0 && !targetHasPin)
            return;

        if (!TryComp<FiringPinHolderComponent>(target, out var targetHolder))
        {
            targetHolder = AddComp<FiringPinHolderComponent>(target);
            if (sourceSettings != null)
            {
                targetHolder.PinLocked = sourceSettings.PinLocked;
                targetHolder.PinExtractionMethod = sourceSettings.PinExtractionMethod;
                targetHolder.PinExtractionDelay = sourceSettings.PinExtractionDelay;
                targetHolder.SupportedPins = sourceSettings.SupportedPins;
                targetHolder.PinExtractionSound = sourceSettings.PinExtractionSound;
                targetHolder.PinInsertionSound = sourceSettings.PinInsertionSound;
            }
        }

        // Новый прототип может добавить собственный пин на MapInit; оставляем только перенесённый.
        if (TryComp<ContainerFillComponent>(target, out var containerFill))
            containerFill.Containers.Remove(FiringPinHolderComponent.PinContainerName);

        if (pins.Count > 0)
            _pendingPins[target] = pins;
    }

    private void CollectPins(FiringPinHolderComponent holder, List<EntityUid> pins)
    {
        if (holder.PinContainer is null)
            return;

        foreach (var pin in holder.PinContainer.ContainedEntities.ToArray())
        {
            _container.Remove(pin, holder.PinContainer, reparent: false, force: true);
            pins.Add(pin);
        }
    }

    private void CollectNestedPins(EntityUid uid, List<EntityUid> pins, ref FiringPinHolderComponent? sourceSettings)
    {
        if (TryComp<FiringPinHolderComponent>(uid, out var holder) && holder.PinContainer is not null)
        {
            sourceSettings ??= holder;
            CollectPins(holder, pins);
        }

        if (!TryComp<ContainerManagerComponent>(uid, out var containers))
            return;

        foreach (var container in containers.Containers.Values)
        {
            foreach (var contained in container.ContainedEntities.ToArray())
            {
                CollectNestedPins(contained, pins, ref sourceSettings);
            }
        }
    }

    private void OnAfterConstructionChange(Entity<FiringPinHolderComponent> ent, ref AfterConstructionChangeEntityEvent args)
    {
        if (!_pendingPins.Remove(ent.Owner, out var pins))
            return;

        foreach (var pin in pins)
        {
            _container.Insert(pin, ent.Comp.PinContainer);
        }
    }
}
