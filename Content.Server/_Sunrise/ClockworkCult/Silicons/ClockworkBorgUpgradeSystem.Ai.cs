using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Server._Sunrise.Turrets;
using Content.Shared.Chat;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Silicons;

public sealed partial class ClockworkBorgUpgradeSystem
{
    #region Station AI Conversion & Cascade

    private bool ConvertStationAi(Entity<StationAiCoreComponent> core, ProtoId<SiliconLawsetPrototype> lawsetId, bool reward = false)
    {
        if (TerminatingOrDeleted(core.Owner) || EntityManager.IsQueuedForDeletion(core.Owner))
            return false;

        var firstConversion = !_convertedAiCoreQuery.HasComp(core.Owner);
        if (!_stationAi.TryGetHeld(core.AsNullable(), out var brainUid))
        {
            if (firstConversion)
                EnsureComp<ClockworkPendingAiCoreComponent>(core.Owner).Reward |= reward;
            return false;
        }

        var aiBrain = brainUid.Value;
        if (TerminatingOrDeleted(aiBrain) || EntityManager.IsQueuedForDeletion(aiBrain) ||
            _mobState.IsDead(aiBrain) || !firstConversion && _cultistQuery.HasComp(aiBrain))
            return false;

        if (firstConversion && !_cultistQuery.HasComp(aiBrain))
        {
            var existing = EntityQueryEnumerator<BorgChassisComponent, BorgTransponderComponent>();
            while (existing.MoveNext(out var uid, out _, out _))
                _parents.ResolveParent(uid);
        }

        RemComp<ClockworkPendingAiCoreComponent>(core.Owner);
        var overlay = EnsureComp<ClockworkConvertedAiCoreComponent>(core.Owner);
        EnsureComp<StationAiTurretControllerComponent>(core.Owner).Profile = overlay.TurretControl;
        EnsureComp<Content.Shared.Silicons.Laws.Components.SiliconLawProviderComponent>(core.Owner);
        _siliconLaw.SetLaws(_siliconLaw.GetLawset(lawsetId).Laws, core.Owner);
        EnsureComp<Content.Server._Sunrise.Silicons.Laws.Components.BlockLawChangeComponent>(core.Owner);
        Dirty(core.Owner, overlay);
        if (!_cultistQuery.HasComp(aiBrain))
            ApplyClockworkSiliconConversion(aiBrain, lawsetId,
                EnsureComp<ClockworkCultistComponent>(aiBrain).MindRoleCultistPrototypeId, reward && firstConversion);
        var convertedBorgs = firstConversion
            ? CascadeConvertStationBorgs(aiBrain, lawsetId, "NanoTrasen", reward) : 0;

        if (_actorQuery.TryGetComponent(aiBrain, out var aiActor))
        {
            var msg = Loc.GetString("clockwork-ai-converted-chat", ("count", convertedBorgs));
            _chatMan.ChatMessageToOne(
                ChatChannel.Server,
                msg,
                ClockworkCultistSystem.FormatCultChatMessage(
                    Loc.GetString("chat-manager-server-wrap-message", ("message", msg))),
                aiBrain,
                false,
                aiActor.PlayerSession.Channel,
                colorOverride: Color.Gold);
        }

        return true;
    }

    private void OnPendingAiCoreBrainInserted(Entity<ClockworkPendingAiCoreComponent> ent, ref Robust.Shared.Containers.EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == StationAiCoreComponent.Container && _aiCoreQuery.TryComp(ent.Owner, out var core))
            ConvertStationAi((ent.Owner, core), ClockworkBorgPreset.Default.LawsetId, ent.Comp.Reward);
    }

    private void OnConvertedAiCoreBrainInserted(Entity<ClockworkConvertedAiCoreComponent> ent, ref Robust.Shared.Containers.EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == StationAiCoreComponent.Container && _aiCoreQuery.TryComp(ent.Owner, out var core))
            ConvertStationAi((ent.Owner, core), ClockworkBorgPreset.Default.LawsetId);
    }

    private int CascadeConvertStationBorgs(EntityUid aiBrain, ProtoId<SiliconLawsetPrototype> lawsetId, ProtoId<Content.Shared.NPC.Prototypes.NpcFactionPrototype> crewFaction, bool reward)
    {
        var count = 0;

        var query = EntityQueryEnumerator<BorgChassisComponent, BorgTransponderComponent>();
        while (query.MoveNext(out var borgUid, out var borgChassis, out _))
        {
            if (_scarabQuery.HasComp(borgUid) || _cultistQuery.HasComp(borgUid) || _mobState.IsDead(borgUid))
                continue;

            if (_blockLawChangeQuery.HasComp(borgUid) || !_faction.IsMember(borgUid, crewFaction) ||
                !_parents.TryGetBoundParent(borgUid, out var parent) || parent != aiBrain)
                continue;

            if (!ConvertBorgWeak((borgUid, borgChassis), lawsetId, reward: reward))
                continue;

            count++;

            if (_actorQuery.TryGetComponent(borgUid, out var borgActor))
            {
                var msg = Loc.GetString("clockwork-ai-cascade-borg-chat");
                _chatMan.ChatMessageToOne(
                    ChatChannel.Server,
                    msg,
                    ClockworkCultistSystem.FormatCultChatMessage(
                        Loc.GetString("chat-manager-server-wrap-message", ("message", msg))),
                    borgUid,
                    false,
                    borgActor.PlayerSession.Channel,
                    colorOverride: Color.Gold);
            }

            _popup.PopupEntity(Loc.GetString("clockwork-borg-converted"), borgUid, PopupType.Large);
        }

        return count;
    }

    private bool HasCultistParent(EntityUid borg) =>
        _parents.TryGetBoundParent(borg, out var brain) && _cultistQuery.HasComp(brain);

    #endregion
}
