using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
/// <summary>
/// Управляет подписанием документов игроками, проверкой возможности подписи и подстановкой поддельных имён.
/// </summary>

namespace Content.Shared._Sunrise.Paper;
/// <summary>
/// Управляет подписанием документов игроками, проверкой возможности подписи и подстановкой поддельных имён.
/// </summary>
public sealed partial class PaperSignSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;

    private static readonly ProtoId<TagPrototype> WriteTag = "Write";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PaperSignComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnGetVerbs(Entity<PaperSignComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        if (!CanSignPaper(ent, args.User))
            return;

        var user = args.User;

        Verb verb = new()
        {
            Text = Loc.GetString("paper-sign-verb"),
            Icon = ent.Comp.SignIcon,
            Act = () => TrySignPaper(ent, user)
        };

        args.Verbs.Add(verb);
    }
    /// <summary>
    /// Пытается подписать документ от имени указанного пользователя.
    /// </summary>
    /// <returns>True, если подпись успешно добавлена; иначе false.</returns>

    public bool TrySignPaper(Entity<PaperSignComponent> ent, EntityUid user)
    {
        if (!CanSignPaper(ent, user))
            return false;

        return SignPaper(ent, user);
    }
    /// <summary>
    /// Проверяет, может ли пользователь подписать документ (лист не пуст, нет запрета письма, дубликата подписи и в руке есть ручка).
    /// </summary>
    /// <returns>True, если все условия для подписи выполнены; иначе false.</returns>

    public bool CanSignPaper(Entity<PaperSignComponent> ent, EntityUid user)
    {
        if (!TryComp<PaperComponent>(ent, out var paper))
            return false;

        if (string.IsNullOrWhiteSpace(paper.Content))
            return false;

        if (HasComp<BlockWritingComponent>(user))
            return false;

        if (ent.Comp.SignedBy.Contains(GetEffectiveSignature(user)))
            return false;

        return HasPenInHands(user);
    }

    private bool SignPaper(Entity<PaperSignComponent> ent, EntityUid user)
    {
        if (!TryComp<PaperComponent>(ent, out var paper))
            return false;

        var signature = GetEffectiveSignature(user);
        ent.Comp.SignedBy.Add(signature);
        Dirty(ent);

        _audio.PlayPredicted(paper.Sound, ent, user);

        _popup.PopupPredicted(
            Loc.GetString("paper-sign-popup-self", ("paper", ent.Owner)),
            Loc.GetString("paper-sign-popup-others", ("user", user), ("paper", ent.Owner)),
            ent,
            user);

        _adminLogger.Add(
            LogType.Chat,
            LogImpact.Low,
            $"{ToPrettyString(user):player} has signed {ToPrettyString(ent):entity} with: {FormattedMessage.EscapeText(signature)}");

        return true;
    }

    private string GetEffectiveSignature(EntityUid user)
    {
        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (TryComp<ForgedSignatureComponent>(item, out var forged) && !string.IsNullOrWhiteSpace(forged.ForgedName))
                return forged.ForgedName;
        }

        return Name(user);
    }

    private bool HasPenInHands(EntityUid user)
    {
        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (_tag.HasTag(item, WriteTag))
                return true;
        }

        return false;
    }
}
