using Content.Shared._Sunrise.ClockworkCult.Components;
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
        if (!_stationAi.TryGetHeld(core.AsNullable(), out var brainUid) || Deleted(brainUid.Value))
            return false;

        var aiBrain = brainUid.Value;
        if (_mobState.IsDead(aiBrain) || _cultistQuery.HasComp(aiBrain))
            return false;

        ApplyClockworkSiliconConversion(aiBrain, lawsetId, EnsureComp<ClockworkCultistComponent>(aiBrain).MindRoleCultistPrototypeId);

        var overlay = EnsureComp<ClockworkConvertedAiCoreComponent>(core.Owner);
        Dirty(core.Owner, overlay);

        var convertedBorgs = CascadeConvertStationBorgs(core.Owner, lawsetId, Comp<ClockworkCultistComponent>(aiBrain).NanoTrasenFactionId);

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
