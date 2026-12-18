using Content.Server.Radio.EntitySystems;
using Content.Server.Store.Systems;
using Content.Shared._Sunrise.Traitor.Uplink;
using Content.Shared.Chat;
using Content.Shared.Inventory.Events;
using Content.Shared.Store.Components;

namespace Content.Server._Sunrise.Traitor.Uplink;

/// <summary>
/// Серверная система, отслеживающая ношение гарнитуры с аплинком и произнесение кодовой фразы.
/// </summary>
public sealed class HeadsetUplinkSystem : EntitySystem
{
    [Dependency] private readonly StoreSystem _store = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeadsetUplinkComponent, GotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<HeadsetUplinkComponent, GotUnequippedEvent>(OnGotUnequipped);
        SubscribeLocalEvent<WearingHeadsetUplinkComponent, EntitySpokeEvent>(
            OnWearingHeadsetSpoke,
            before: new[] { typeof(HeadsetSystem) });
    }

    private void OnGotEquipped(Entity<HeadsetUplinkComponent> ent, ref GotEquippedEvent args)
    {
        if (args.Slot != "ears")
            return;

        EnsureComp<WearingHeadsetUplinkComponent>(args.EquipTarget).Headset = ent;
    }

    private void OnGotUnequipped(Entity<HeadsetUplinkComponent> ent, ref GotUnequippedEvent args)
    {
        if (args.Slot != "ears")
            return;

        RemCompDeferred<WearingHeadsetUplinkComponent>(args.EquipTarget);
    }

    private void OnWearingHeadsetSpoke(EntityUid uid, WearingHeadsetUplinkComponent component, EntitySpokeEvent args)
    {
        if (!TryComp<HeadsetUplinkComponent>(component.Headset, out var uplinkComp)
            || string.IsNullOrWhiteSpace(uplinkComp.Codephrase))
        {
            return;
        }

        if (!TryComp<RemoteStoreComponent>(component.Headset, out var remoteStore))
            return;

        var normalizedMessage = args.Message.Trim().TrimEnd('.', '!', '?');
        if (!string.Equals(normalizedMessage, uplinkComp.Codephrase, StringComparison.OrdinalIgnoreCase))
            return;

        args.Channel = null;
        _store.ToggleSunriseHeadsetUplinkUi(uid, component.Headset, remoteStore);
    }
}
