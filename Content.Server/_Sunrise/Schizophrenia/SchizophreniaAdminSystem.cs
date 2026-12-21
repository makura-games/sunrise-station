using Content.Server.Administration.Managers;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.Administration;
using Content.Shared.Mobs.Components;
using Content.Shared.Traits;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Schizophrenia;

public sealed partial class SchizophreniaSystem
{
    [Dependency] private IAdminManager _adminManager = default!;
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

    private void OnAdminTriggerEvent(SchizophreniaAdminTriggerEvent ev, EntitySessionEventArgs args)
    {
        if (!_adminManager.HasAdminFlag(args.SenderSession, AdminFlags.Fun))
            return;

        var target = GetEntity(ev.Target);
        if (!TryComp<ActorComponent>(target, out var targetActor))
            return;

        var comp = CompOrNull<SchizophreniaComponent>(target) ?? new SchizophreniaComponent();
        TriggerHallucinationByType((target, comp), targetActor.PlayerSession, ev.Type, ev.CustomText);
    }

    private void OnAdminToggleEvent(SchizophreniaAdminToggleEvent ev, EntitySessionEventArgs args)
    {
        if (!_adminManager.HasAdminFlag(args.SenderSession, AdminFlags.Fun))
            return;

        var target = GetEntity(ev.Target);
        if (!Exists(target))
            return;

        if (HasComp<SchizophreniaComponent>(target))
        {
            RemComp<SchizophreniaComponent>(target);
            return;
        }

        var comp = EnsureComp<SchizophreniaComponent>(target);
        if (_proto.TryIndex(SchizophreniaTraitId, out var traitProto))
        {
            foreach (var special in traitProto.Specials)
            {
                special.AfterEquip(target);
            }
        }

        EnsureComp<SchizophreniaComponent>(target);
    }
}
