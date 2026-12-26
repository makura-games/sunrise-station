using Content.Server._Sunrise.Chat.Sanitization;
using Content.Server.Store.Systems;
using Content.Shared._Sunrise.Traitor.Uplink;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Inventory.Events;
using Content.Shared.Store;
using Content.Shared.Store.Components;

namespace Content.Server._Sunrise.Traitor.Uplink;

/// <summary>
/// Серверная система, отслеживающая ношение гарнитуры с аплинком, блокировку и произнесение кодовой фразы.
/// </summary>
public sealed partial class HeadsetUplinkSystem : EntitySystem
{
    [Dependency] private StoreSystem _store = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeadsetUplinkComponent, GotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<HeadsetUplinkComponent, GotUnequippedEvent>(OnGotUnequipped);
        SubscribeLocalEvent<HeadsetUplinkComponent, BoundUIClosedEvent>(OnBoundUiClosed);
        SubscribeLocalEvent<HeadsetUplinkComponent, BoundUserInterfaceMessageAttempt>(OnBoundUiMessageAttempt);
        SubscribeLocalEvent<HeadsetUplinkComponent, CurrencyInsertAttemptEvent>(OnCurrencyInsertAttempt);
        SubscribeLocalEvent<WearingHeadsetUplinkComponent, TrySendChatMessageEvent>(OnTrySendChatMessage);
        SubscribeLocalEvent<HeadsetUplinkComponent, CurrencyInsertAttemptEvent>(OnCurrencyInsertAttempt);
    }

    private void OnCurrencyInsertAttempt(Entity<HeadsetUplinkComponent> ent, ref CurrencyInsertAttemptEvent args)
    {
        if (!ent.Comp.IsUnlocked)
            args.Cancel();
    }

    private void OnGotEquipped(Entity<HeadsetUplinkComponent> ent, ref GotEquippedEvent args)
    {
        if (args.Slot != "ears")
            return;

        EnsureComp<WearingHeadsetUplinkComponent>(args.EquipTarget).Headset = ent;

        if (ent.Comp.IsUnlocked && TryComp<RemoteStoreComponent>(ent, out var remoteStore))
        {
            _store.OpenSunriseHeadsetUplinkUi(args.EquipTarget, ent, remoteStore);
        }
    }

    private void OnGotUnequipped(Entity<HeadsetUplinkComponent> ent, ref GotUnequippedEvent args)
    {
        if (args.Slot != "ears")
            return;

        RemComp<WearingHeadsetUplinkComponent>(args.EquipTarget);
    }

    private void OnBoundUiClosed(Entity<HeadsetUplinkComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!args.UiKey.Equals(StoreUiKey.Key))
            return;

        if (!ent.Comp.IsUnlocked)
            return;

        if (!TryComp<WearingHeadsetUplinkComponent>(args.Actor, out var wearingHeadsetUplink)
            || wearingHeadsetUplink.Headset != ent.Owner)
        {
            return;
        }

        ent.Comp.IsUnlocked = false;
        Dirty(ent);
    }

    private void OnBoundUiMessageAttempt(Entity<HeadsetUplinkComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (!args.UiKey.Equals(StoreUiKey.Key))
            return;

        if (args.Message is CloseBoundInterfaceMessage)
            return;

        if (!ent.Comp.IsUnlocked)
            args.Cancel();
    }

    private void OnTrySendChatMessage(EntityUid uid, WearingHeadsetUplinkComponent component, ref TrySendChatMessageEvent args)
    {
        if (args.Cancelled || args.IcChatType is not (InGameICChatType.Speak or InGameICChatType.Whisper))
            return;

        if (!_actionBlocker.CanSpeak(uid))
            return;

        if (!TryComp<HeadsetUplinkComponent>(component.Headset, out var headsetUplink)
            || string.IsNullOrWhiteSpace(headsetUplink.Codephrase))
        {
            return;
        }

        if (!TryComp<RemoteStoreComponent>(component.Headset, out var remoteStore))
            return;

        var normalizedMessage = NormalizeSpokenPhrase(args.Message);
        if (!string.Equals(normalizedMessage, headsetUplink.Codephrase, StringComparison.OrdinalIgnoreCase))
            return;

        args.Cancelled = true;
        headsetUplink.IsUnlocked = !headsetUplink.IsUnlocked;
        Dirty(component.Headset, headsetUplink);

        if (headsetUplink.IsUnlocked)
        {
            _store.OpenSunriseHeadsetUplinkUi(uid, component.Headset, remoteStore);
        }
        else
        {
            _store.CloseSunriseHeadsetUplinkUi(uid, component.Headset);
        }
    }

    private static string NormalizeSpokenPhrase(string rawMessage)
    {
        var text = rawMessage.Trim();

        if (text.StartsWith(';') || text.StartsWith('.'))
        {
            text = text[1..].TrimStart();
        }
        else if (text.StartsWith(':') && text.Length > 2 && char.IsLetter(text[1]))
        {
            text = text[2..].TrimStart();
        }

        return text.TrimEnd('.', '!', '?').Trim();
    }
}
