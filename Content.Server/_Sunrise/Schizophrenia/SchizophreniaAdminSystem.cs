using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Traits;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Schizophrenia;

public sealed partial class SchizophreniaSystem
{
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<TraitPrototype> SchizophreniaTraitId = "Schizophrenia";

    [SubscribeLocalEvent]
    private void OnGetTricksVerbs(Entity<MobStateComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!TryComp<ActorComponent>(args.User, out var adminActor))
            return;

        if (!_adminManager.HasAdminFlag(adminActor.PlayerSession, AdminFlags.Fun))
            return;

        if (!HasComp<ActorComponent>(ent.Owner))
            return;

        var target = ent.Owner;
        var adminSession = adminActor.PlayerSession;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("schizophrenia-tricks-verb"),
            Message = Loc.GetString("schizophrenia-tricks-verb-desc"),
            Category = VerbCategory.Tricks,
            Icon = new SpriteSpecifier.Rsi(new ResPath("Mobs/Species/Human/organs.rsi"), "brain"),
            Act = () => RaiseNetworkEvent(new SchizophreniaOpenAdminUiEvent(GetNetEntity(target)), adminSession)
        });
    }
    [SubscribeNetworkEvent]
    private void OnAdminActionEvent(SchizophreniaAdminActionEvent ev, EntitySessionEventArgs args)
    {
        if (!_adminManager.HasAdminFlag(args.SenderSession, AdminFlags.Fun))
            return;

        var target = GetEntity(ev.Target);
        if (!Exists(target))
            return;

        var adminName = args.SenderSession.Name;

        switch (ev.Action)
        {
            case SchizophreniaAdminAction.Toggle:
                if (HasComp<SchizophreniaComponent>(target))
                {
                    RemComp<SchizophreniaComponent>(target);
                    _adminLogger.Add(LogType.AdminMessage, LogImpact.Medium,
                        $"Администратор {adminName} удалил шизофрению у игрока {ToPrettyString(target):target}");
                    return;
                }

                EnsureComp<SchizophreniaComponent>(target);
                if (_proto.TryIndex(SchizophreniaTraitId, out var traitProto))
                {
                    foreach (var special in traitProto.Specials)
                        special.AfterEquip(target);
                }

                _adminLogger.Add(LogType.AdminMessage, LogImpact.Medium,
                    $"Администратор {adminName} выдал шизофрению игроку {ToPrettyString(target):target}");
                break;

            case SchizophreniaAdminAction.StageDown:
            case SchizophreniaAdminAction.StageUp:
                if (!TryComp<SchizophreniaComponent>(target, out var comp))
                {
                    if (args.SenderSession.AttachedEntity is { } adminEnt)
                        // Server-only: уведомление администратора при обработке серверного админ-события
                        _popup.PopupEntity(Loc.GetString("schizophrenia-admin-no-comp"), adminEnt, adminEnt, PopupType.MediumCaution);
                    return;
                }

                var cfg = _proto.Index(comp.Config);
                var delta = ev.Action == SchizophreniaAdminAction.StageUp ? 1 : -1;
                var oldStage = comp.SeverityStage;
                var newStage = (short)Math.Clamp(oldStage + delta, 0, cfg.MaxSeverityStage);
                if (newStage == oldStage)
                    return;

                var now = _timing.CurTime;
                comp.SeverityStage = newStage;
                comp.EctShocksApplied = 0;

                if (newStage >= cfg.MaxSeverityStage)
                {
                    comp.NextStageIncreaseTime = TimeSpan.Zero;
                    ScheduleNextSocialSymptom(comp, now);
                }
                else
                {
                    comp.NextSocialSymptomTime = TimeSpan.Zero;
                    ScheduleNextStageIncrease(comp, now);
                }

                Dirty(target, comp);
                UpdateSeverityAlert(target, comp);
                _adminLogger.Add(LogType.AdminMessage, LogImpact.Medium,
                    $"Администратор {adminName} изменил стадию шизофрении игрока {ToPrettyString(target):target} с {oldStage} на {newStage}");
                break;

            case SchizophreniaAdminAction.Trigger:
                if (!TryComp<ActorComponent>(target, out var targetActor))
                    return;

                var targetComp = CompOrNull<SchizophreniaComponent>(target) ?? new SchizophreniaComponent();
                TriggerHallucinationByType(target, targetComp, targetActor.PlayerSession, ev.Type, ev.CustomText);

                var customNote = string.IsNullOrWhiteSpace(ev.CustomText) ? string.Empty : $" (текст: \"{ev.CustomText}\")";
                _adminLogger.Add(LogType.AdminMessage, LogImpact.Medium,
                    $"Администратор {adminName} вызвал галлюцинацию {ev.Type}{customNote} у игрока {ToPrettyString(target):target}");
                break;
        }
    }
}
