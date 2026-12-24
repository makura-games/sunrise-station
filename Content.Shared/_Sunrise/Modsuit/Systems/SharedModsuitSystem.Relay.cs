using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._Sunrise.Modsuit.Systems;

/// <summary>
/// Передача работающим модулям событий, которые приходят костюму через инвентарь владельца.
/// </summary>
public abstract partial class SharedModsuitSystem
{
    private void InitializeRelay()
    {
        SubscribeLocalEvent<ModsuitComponent, InventoryRelayedEvent<AttackedEvent>>(RelayInventoryEvent);
        SubscribeLocalEvent<ModsuitComponent, InventoryRelayedEvent<DamageModifyEvent>>(RelayInventoryEvent);
        SubscribeLocalEvent<ModsuitComponent, InventoryRelayedEvent<IsWeightlessEvent>>(RelayInventoryEvent);
        SubscribeLocalEvent<ModsuitComponent, InventoryRelayedEvent<MeleeAttackEvent>>(RelayInventoryEvent);
        SubscribeLocalEvent<ModsuitComponent, InventoryRelayedEvent<SelfBeforeGunShotEvent>>(RelayInventoryEvent);
        SubscribeLocalEvent<ModsuitComponent, InventoryRelayedEvent<TransformSpeakerNameEvent>>(RelayInventoryEvent);
    }

    private void RelayInventoryEvent<TEvent>(Entity<ModsuitComponent> ent, ref InventoryRelayedEvent<TEvent> args)
        where TEvent : notnull
    {
        var ev = new ModsuitModuleRelayedEvent<TEvent>(ent, args.Args);

        foreach (var module in GetModules(ent))
        {
            if (IsModuleWorking(ent, module))
                RaiseLocalEvent(module, ref ev);
        }

        args.Args = ev.Args;
    }
}
