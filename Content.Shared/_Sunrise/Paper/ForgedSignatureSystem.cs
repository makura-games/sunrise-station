using Content.Shared.Administration.Logs;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Robust.Shared.Utility;


namespace Content.Shared._Sunrise.Paper;

public sealed partial class ForgedSignatureSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ForgedSignatureComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<ForgedSignatureComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerbs);
        SubscribeLocalEvent<ForgedSignatureComponent, ExaminedEvent>(OnExamined);
        Subs.BuiEvents<ForgedSignatureComponent>(ForgedSignatureUiKey.Key, subs =>
        {
            subs.Event<ForgedSignatureChangedMessage>(OnSignatureChanged);
        });
    }

    private void OnUseInHand(Entity<ForgedSignatureComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryOpenUi((ent.Owner, ent.Comp), args.User, toggle: true);
    }

    private void OnGetAltVerbs(Entity<ForgedSignatureComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!CanOpenUi((ent.Owner, ent.Comp), args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("forged-signature-verb"),
            Act = () => TryOpenUi((ent.Owner, ent.Comp), user)
        });
    }

    private void OnExamined(Entity<ForgedSignatureComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var current = string.IsNullOrWhiteSpace(ent.Comp.ForgedName)
            ? Loc.GetString("forged-signature-examine-none")
            : FormattedMessage.EscapeText(ent.Comp.ForgedName);

        args.PushMarkup(Loc.GetString("forged-signature-examine", ("signature", current)));
    }

    private void OnSignatureChanged(Entity<ForgedSignatureComponent> ent, ref ForgedSignatureChangedMessage args)
    {
        TrySetSignature((ent.Owner, ent.Comp), args.Signature, args.Actor);
    }

    public bool TryOpenUi(Entity<ForgedSignatureComponent?> ent, EntityUid user, bool toggle = false)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanOpenUi(ent, user))
            return false;

        return OpenUi((ent.Owner, ent.Comp), user, toggle);
    }

    public bool CanOpenUi(Entity<ForgedSignatureComponent?> ent, EntityUid user)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        return _actionBlocker.CanInteract(user, ent.Owner)
            && _interaction.InRangeUnobstructed(user, ent.Owner);
    }

    private bool OpenUi(Entity<ForgedSignatureComponent> ent, EntityUid user, bool toggle)
    {
        if (toggle)
            return _ui.TryToggleUi(ent.Owner, ForgedSignatureUiKey.Key, user);

        _ui.OpenUi(ent.Owner, ForgedSignatureUiKey.Key, user);
        return true;
    }

    public bool TrySetSignature(Entity<ForgedSignatureComponent?> ent, string signature, EntityUid? user = null)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanSetSignature(ent, signature, user))
            return false;

        SetSignature((ent.Owner, ent.Comp), signature, user);
        return true;
    }

    public bool CanSetSignature(Entity<ForgedSignatureComponent?> ent, string signature, EntityUid? user = null)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (user != null && !_interaction.InRangeUnobstructed(user.Value, ent.Owner))
            return false;

        return true;
    }

    private void SetSignature(Entity<ForgedSignatureComponent> ent, string signature, EntityUid? user = null)
    {
        var text = signature.Trim();
        var maxLength = ent.Comp.MaxLength;

        if (maxLength <= 0)
        {
            text = string.Empty;
        }
        else if (text.Length > maxLength)
        {
            var cutLength = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
            text = text[..cutLength].TrimEnd();
        }

        var changed = ent.Comp.ForgedName != text;
        ent.Comp.ForgedName = text;
        Dirty(ent);

        if (!changed || user == null)
            return;

        _adminLogger.Add(
            LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(user.Value):player} set forged signature on {ToPrettyString(ent):entity} to: '{FormattedMessage.EscapeText(text)}'");
    }
}
