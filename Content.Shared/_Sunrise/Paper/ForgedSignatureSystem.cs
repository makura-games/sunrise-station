using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Paper;

public sealed class ForgedSignatureSystem : EntitySystem
{
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly ISharedAdminLogManager _adminLogger = default!;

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

        args.Handled = _ui.TryToggleUi(ent.Owner, ForgedSignatureUiKey.Key, args.User);
    }

    private void OnGetAltVerbs(Entity<ForgedSignatureComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("forged-signature-verb"),
            Act = () => _ui.OpenUi(ent.Owner, ForgedSignatureUiKey.Key, user)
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
        var text = args.Signature.Trim();
        if (text.Length > ent.Comp.MaxLength)
            text = text[..ent.Comp.MaxLength];

        if (ent.Comp.ForgedName == text)
            return;

        ent.Comp.ForgedName = text;
        Dirty(ent);

        _adminLogger.Add(
            LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(args.Actor):player} set forged signature on {ToPrettyString(ent):entity} to: '{FormattedMessage.EscapeText(text)}'");
    }
}
