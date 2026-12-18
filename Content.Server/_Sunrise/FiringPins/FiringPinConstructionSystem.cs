using Content.Server.Construction;
using Content.Shared._Sunrise.FiringPins;
using Content.Shared.Containers;
using Robust.Shared.Containers;
using System.Linq;

namespace Content.Server._Sunrise.FiringPins;

/// <summary>
/// Переносит установленные ударники при замене сущности графом конструкции.
/// </summary>
public sealed partial class FiringPinConstructionSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FiringPinHolderComponent, ConstructionChangeEntityEvent>(OnConstructionChange);
    }

    private void OnConstructionChange(Entity<FiringPinHolderComponent> ent, ref ConstructionChangeEntityEvent args)
    {
        // Событие направлено обеим сущностям; перенос выполняем только со старой.
        if (args.Old != ent.Owner || ent.Comp.PinContainer is null)
            return;

        var target = args.New;
        var pins = ent.Comp.PinContainer.ContainedEntities.ToArray();
        if (pins.Length == 0)
        {
            // Граф мог уже перенести объявленный контейнер вместе с пином.
            if (!TryComp<FiringPinHolderComponent>(target, out _) ||
                !_container.TryGetContainer(target, FiringPinHolderComponent.PinContainerName, out var existingContainer) ||
                existingContainer.ContainedEntities.Count == 0)
                return;

            if (TryComp<ContainerFillComponent>(target, out var existingFill))
                existingFill.Containers.Remove(FiringPinHolderComponent.PinContainerName);

            return;
        }

        if (!TryComp<FiringPinHolderComponent>(target, out var targetHolder))
        {
            targetHolder = AddComp<FiringPinHolderComponent>(target);
            targetHolder.PinLocked = ent.Comp.PinLocked;
            targetHolder.PinExtractionMethod = ent.Comp.PinExtractionMethod;
            targetHolder.PinExtractionDelay = ent.Comp.PinExtractionDelay;
            targetHolder.SupportedPins = ent.Comp.SupportedPins;
            targetHolder.PinExtractionSound = ent.Comp.PinExtractionSound;
            targetHolder.PinInsertionSound = ent.Comp.PinInsertionSound;
        }

        var targetContainer = _container.EnsureContainer<Container>(target, FiringPinHolderComponent.PinContainerName);
        targetHolder.PinContainer = targetContainer;

        // Убираем штатный ударник нового прототипа, чтобы MapInit не добавил его поверх перенесённого.
        if (TryComp<ContainerFillComponent>(target, out var containerFill))
            containerFill.Containers.Remove(FiringPinHolderComponent.PinContainerName);

        // Если граф уже перенёс этот контейнер, его содержимое уже находится на новой сущности.
        if (targetContainer.ContainedEntities.Count > 0)
            return;

        foreach (var pin in pins)
        {
            _container.Remove(pin, ent.Comp.PinContainer, reparent: false, force: true);
            _container.Insert(pin, targetContainer);
        }
    }
}
