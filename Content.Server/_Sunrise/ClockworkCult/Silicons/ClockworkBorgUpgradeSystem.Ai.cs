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

    private bool ConvertStationAi(Entity<StationAiCoreComponent> core, ProtoId<SiliconLawsetPrototype> lawsetId)
    {
        if (TerminatingOrDeleted(core.Owner))
            return false;

        var hasBrain = _stationAi.TryGetHeld(core.AsNullable(), out var brainUid);
        if (hasBrain && (TerminatingOrDeleted(brainUid!.Value) || _mobState.IsDead(brainUid.Value)))
            return false;

        var firstConversion = !HasComp<ClockworkConvertedAiCoreComponent>(core.Owner);
        if (!firstConversion && (!hasBrain || _cultistQuery.HasComp(brainUid!.Value)))
            return false;

        var overlay = EnsureComp<ClockworkConvertedAiCoreComponent>(core.Owner);
        EnsureComp<StationAiTurretControllerComponent>(core.Owner).Profile = overlay.TurretControl;
        EnsureComp<Content.Shared.Silicons.Laws.Components.SiliconLawProviderComponent>(core.Owner);
        _siliconLaw.SetLaws(_siliconLaw.GetLawset(lawsetId).Laws, core.Owner);
        EnsureComp<Content.Server._Sunrise.Silicons.Laws.Components.BlockLawChangeComponent>(core.Owner);
        Dirty(core.Owner, overlay);
        if (!hasBrain)
        {
            if (firstConversion)
                CascadeConvertStationBorgs(core.Owner, lawsetId, "NanoTrasen");
            return true;
        }
        var aiBrain = brainUid!.Value;
        if (!_mobState.IsDead(aiBrain) && !_cultistQuery.HasComp(aiBrain))
            ApplyClockworkSiliconConversion(aiBrain, lawsetId, EnsureComp<ClockworkCultistComponent>(aiBrain).MindRoleCultistPrototypeId);
        var convertedBorgs = firstConversion
            ? CascadeConvertStationBorgs(core.Owner, lawsetId, "NanoTrasen") : 0;

        if (_actorQuery.TryGetComponent(aiBrain, out var aiActor))
        {
            var msg = Loc.GetString("clockwork-ai-converted-chat", ("count", convertedBorgs));
            _chatMan.ChatMessageToOne(
                ChatChannel.Server,
                msg,
                Loc.GetString("chat-manager-server-wrap-message", ("message", msg)),
                aiBrain,
                false,
                aiActor.PlayerSession.Channel,
                colorOverride: Color.Gold);
        }

        return true;
    }

    private void OnConvertedAiCoreBrainInserted(Entity<ClockworkConvertedAiCoreComponent> ent, ref Robust.Shared.Containers.EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == StationAiCoreComponent.Container && _aiCoreQuery.TryComp(ent.Owner, out var core))
            ConvertStationAi((ent.Owner, core), ClockworkBorgPreset.Default.LawsetId);
    }

    private int CascadeConvertStationBorgs(EntityUid aiCore, ProtoId<SiliconLawsetPrototype> lawsetId, ProtoId<Content.Shared.NPC.Prototypes.NpcFactionPrototype> crewFaction)
    {
        var aiStation = _station.GetOwningStation(aiCore);
        var aiXform = _xformQuery.GetComponent(aiCore);
        var count = 0;

        var query = EntityQueryEnumerator<BorgChassisComponent, TransformComponent>();
        while (query.MoveNext(out var borgUid, out var borgChassis, out var borgXform))
        {
            if (_scarabQuery.HasComp(borgUid) || _cultistQuery.HasComp(borgUid) || _mobState.IsDead(borgUid))
                continue;

            // Обращаем строго станционных киборгов NT (с транспондером, без BlockLawChange и во фракции NanoTrasen).
            if (!_transponderQuery.HasComp(borgUid)
                || _blockLawChangeQuery.HasComp(borgUid)
                || !_faction.IsMember(borgUid, crewFaction))
            {
                continue;
            }

            var sameScope = aiStation != null
                ? _station.GetOwningStation(borgUid, borgXform) == aiStation
                : borgXform.MapID == aiXform.MapID;

            if (!sameScope)
                continue;

            if (!ConvertBorgWeak((borgUid, borgChassis), lawsetId))
                continue;

            count++;

            if (_actorQuery.TryGetComponent(borgUid, out var borgActor))
            {
                var msg = Loc.GetString("clockwork-ai-cascade-borg-chat");
                _chatMan.ChatMessageToOne(
                    ChatChannel.Server,
                    msg,
                    Loc.GetString("chat-manager-server-wrap-message", ("message", msg)),
                    borgUid,
                    false,
                    borgActor.PlayerSession.Channel,
                    colorOverride: Color.Gold);
            }

            _popup.PopupEntity(Loc.GetString("clockwork-borg-converted"), borgUid, PopupType.Large);
        }

        return count;
    }

    private bool HasCultistAiOnStation(EntityUid borgUid)
    {
        var borgStation = _station.GetOwningStation(borgUid);
        var borgXform = _xformQuery.GetComponent(borgUid);

        var query = EntityQueryEnumerator<StationAiCoreComponent, TransformComponent>();
        while (query.MoveNext(out var coreUid, out var coreComp, out var coreXform))
        {
            var sameScope = borgStation != null
                ? _station.GetOwningStation(coreUid, coreXform) == borgStation
                : coreXform.MapID == borgXform.MapID;

            if (!sameScope)
                continue;

            if (HasComp<ClockworkConvertedAiCoreComponent>(coreUid))
                return true;

            if (_stationAi.TryGetHeld((coreUid, coreComp), out var brainUid)
                && _cultistQuery.HasComp(brainUid.Value)
                && !_mobState.IsDead(brainUid.Value))
            {
                return true;
            }
        }

        return false;
    }

    #endregion
}
