using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Не даёт включить модуль с пустым гнездом и выключает его, если предмет вынули.
/// </summary>
public sealed partial class SocketModsuitModuleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SocketModsuitModuleComponent, ModsuitModuleInstallAttemptEvent>(OnInstallAttempt);
        SubscribeLocalEvent<SocketModsuitModuleComponent, ModsuitModuleUseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<SocketModsuitModuleComponent, EntRemovedFromContainerMessage>(OnEntRemoved);
        SubscribeLocalEvent<SocketModsuitModuleComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInstallAttempt(Entity<SocketModsuitModuleComponent> ent, ref ModsuitModuleInstallAttemptEvent args)
    {
        // Пустое гнездо блокирует установку, если прототип не разрешил обратное.
        if (ent.Comp.NoCoreInsert || IsFilled(ent))
            return;

        args.Cancelled = true;
        args.Reason = ent.Comp.EmptyReason;
    }

    private void OnUseAttempt(Entity<SocketModsuitModuleComponent> ent, ref ModsuitModuleUseAttemptEvent args)
    {
        if (IsFilled(ent))
            return;

        args.Cancelled = true;
        args.Reason = ent.Comp.EmptyReason;
    }

    private void OnEntRemoved(Entity<SocketModsuitModuleComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!_timing.ApplyingState && args.Container.ID == ent.Comp.SlotId)
            _modsuit.DisableModule(ent.Owner);
    }

    private void OnExamined(Entity<SocketModsuitModuleComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && !IsFilled(ent))
            args.PushMarkup(Loc.GetString(ent.Comp.EmptyReason));
    }

    private bool IsFilled(Entity<SocketModsuitModuleComponent> ent)
    {
        return _itemSlots.GetItemOrNull(ent.Owner, ent.Comp.SlotId) != null;
    }
}
