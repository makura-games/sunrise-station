using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Server.Chat.Systems;
using Content.Shared._Sunrise.Silicons.Laws.Components;
using Content.Shared.Chat;
using Content.Shared.Emag.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Robust.Shared.Player;

// ReSharper disable once CheckNamespace
namespace Content.Server.Silicons.Laws;

public sealed partial class SiliconLawSystem
{
    [Dependency] private ChatSystem _chatSystem = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>Борг получает собственную копию законов, включая адресата подчинения.</summary>
    internal void AssignBorgLaws(Entity<SiliconLawProviderComponent> borg, SiliconLawset source)
    {
        borg.Comp.Lawset = source.Clone();
        NotifyLawsChanged(borg);
    }

    /// <summary>
    /// Возвращает законы борга к станционным (законы ИИ, если есть, иначе стандартный набор экипажа) и снимает статус сабверта.
    /// </summary>
    internal void ResetBorgLawsToCrew(Entity<SiliconLawProviderComponent> borg, SiliconLawset? aiLaws)
    {
        borg.Comp.Subverted = false;
        if (_mind.TryGetMind(borg.Owner, out var mindId, out _))
            RemoveSubvertedSiliconRole(mindId);

        if (aiLaws != null)
        {
            borg.Comp.Lawset = aiLaws.Clone();
        }
        else
        {
            borg.Comp.Laws = DefaultCrewLawset;
            borg.Comp.Lawset = GetLawset(DefaultCrewLawset);
        }

        NotifyLawsChanged(borg, borg.Comp.LawUploadSound);
    }

    private string? GetParentAiName(EntityUid uid)
    {
        if (!HasComp<Content.Shared.Silicons.Borgs.Components.BorgChassisComponent>(uid))
            return null;

        var parents = EntityManager.System<Content.Server._Sunrise.Silicons.StationAiBorgParentSystem>();
        return TryComp<Content.Server._Sunrise.Silicons.BorgAiParentComponent>(uid, out var link) &&
               parents.IsLinked(uid, link.Parent) ? Name(link.Parent) : string.Empty;
    }

    internal void RefreshBorgLaws(EntityUid borg)
    {
        if (!_userInterface.IsUiOpen(borg, SiliconLawsUiKey.Key) ||
            !_userInterface.TryGetUiState<SiliconLawBuiState>(borg, SiliconLawsUiKey.Key, out var old) ||
            !TryComp<SiliconLawBoundComponent>(borg, out var bound))
            return;

        var parent = GetParentAiName(borg);
        if (parent == old.ParentAi && old.Version == bound.Version)
            return;

        _userInterface.SetUiState(borg, SiliconLawsUiKey.Key,
            new SiliconLawBuiState(GetLaws(borg).Laws, old.RadioChannels, bound.Version) { ParentAi = parent });
    }

    private void InitializeSunrise()
    {
        SubscribeLocalEvent<SiliconLawProviderComponent, GotEmaggedEvent>(OnLawboardGotEmagged);
    }

    private bool TryApplyLawsetEmag(
        EntityUid uid,
        SiliconLawProviderComponent component,
        ref SiliconEmaggedEvent args)
    {
        if (args.EmagUid is not { } emagUid ||
            !TryComp<LawsetEmagComponent>(emagUid, out var lawsetEmag))
        {
            return false;
        }

        component.Laws = lawsetEmag.Lawset;
        component.Lawset = GetLawset(lawsetEmag.Lawset);
        _chatSystem.TrySendInGameICMessage(uid, Loc.GetString("borg-emagged-message"), InGameICChatType.Emote, false, isFormatted: true);
        NotifyLawsetEmagged(uid);
        EnsureComp<BlockLawChangeComponent>(uid);
        return true;
    }

    private void OnRegularEmagLawsAdded(EntityUid uid)
    {
        _chatSystem.TrySendInGameICMessage(uid, Loc.GetString("borg-emagged-message"), InGameICChatType.Emote, false, isFormatted: true);
        EnsureComp<BlockLawChangeComponent>(uid);
    }

    private void OnLawboardGotEmagged(Entity<SiliconLawProviderComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction))
            return;

        if (HasComp<SiliconLawBoundComponent>(ent))
            return;

        if (args.EmagUid is not { } emagUid ||
            !TryComp<LawsetEmagComponent>(emagUid, out var lawsetEmag) ||
            !lawsetEmag.AffectsLawboards)
        {
            return;
        }

        ent.Comp.Laws = lawsetEmag.Lawset;
        ent.Comp.Lawset = GetLawset(lawsetEmag.Lawset);

        _popup.PopupEntity(Loc.GetString("lawboard-emag-popup"), ent.Owner, args.UserUid);

        args.Repeatable = true;
        args.Handled = true;
    }

    private void NotifyLawsetEmagged(EntityUid uid)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        var msg = Loc.GetString("freemag-borg-freed");
        var wrappedMessage = Loc.GetString("chat-manager-server-wrap-message", ("message", msg));
        _chatManager.ChatMessageToOne(ChatChannel.Server, msg, wrappedMessage, uid, false, actor.PlayerSession.Channel,
            colorOverride: Color.LimeGreen);
    }
}
