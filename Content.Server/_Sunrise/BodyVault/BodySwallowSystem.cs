using Content.Server.Administration.Logs;
using Content.Shared._Sunrise.BodyVault;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;

namespace Content.Server._Sunrise.BodyVault;

/// <summary>
/// Даёт мобам поглощать павших: заметно для окружающих и с задержкой, чтобы тело успели отбить.
/// </summary>
public sealed partial class BodySwallowSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private BodyVaultSystem _vault = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private EntityQuery<BodyVaultComponent> _vaultQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BodySwallowerComponent, UserActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<BodySwallowerComponent, BodySwallowDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<BodySwallowerComponent, ExaminedEvent>(OnExamined);
    }

    private void OnActivate(Entity<BodySwallowerComponent> ent, ref UserActivateInWorldEvent args)
    {
        if (!args.Handled)
            args.Handled = TryStartSwallowing(ent, args.Target);
    }

    private void OnDoAfter(Entity<BodySwallowerComponent> ent, ref BodySwallowDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } body)
            return;

        args.Handled = TrySwallow(ent, body);
    }

    private void OnExamined(Entity<BodySwallowerComponent> ent, ref ExaminedEvent args)
    {
        if (_vaultQuery.TryComp(ent, out var vault) && vault.Bodies.Count > 0)
            args.PushMarkup(Loc.GetString("sunrise-body-vault-examine-swallowed"));
    }

    private bool TryStartSwallowing(Entity<BodySwallowerComponent> ent, EntityUid body)
    {
        if (!_vaultQuery.TryComp(ent, out var vault) || !_vault.CanStore((ent, vault), body))
            return false;

        var doAfter = new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new BodySwallowDoAfterEvent(), ent, body)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return false;

        ShowPopup("sunrise-body-vault-swallowing", ent, body);
        return true;
    }

    private bool TrySwallow(Entity<BodySwallowerComponent> ent, EntityUid body)
    {
        if (!_vaultQuery.TryComp(ent, out var vault) || !_vault.TryStore((ent, vault), body))
            return false;

        ShowPopup("sunrise-body-vault-swallowed", ent, body);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _adminLogger.Add(LogType.Action,
            LogImpact.Medium,
            $"{ToPrettyString(ent):actor} swallowed the body of {ToPrettyString(body):target}");
        return true;
    }

    private void ShowPopup(LocId message, EntityUid swallower, EntityUid body)
    {
        _popup.PopupEntity(
            Loc.GetString(message, ("swallower", swallower), ("body", Identity.Entity(body, EntityManager))),
            swallower,
            PopupType.LargeCaution);
    }
}
