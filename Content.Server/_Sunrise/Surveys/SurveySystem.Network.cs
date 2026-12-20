using Content.Shared._Sunrise.Surveys;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Surveys;

public sealed partial class SurveySystem
{
    [Dependency] private IServerNetManager _net = default!;

    private void InitializeMessages()
    {
        _net.RegisterNetMessage<MsgSurveyCatalog>(accept: NetMessageAccept.Client);
        _net.RegisterNetMessage<MsgSurveyLibrary>(accept: NetMessageAccept.Client);
        _net.RegisterNetMessage<MsgSurveyPetitions>(accept: NetMessageAccept.Client);
        _net.RegisterNetMessage<MsgSurveySubmission>(accept: NetMessageAccept.Client);
    }

    private void Send(AvailableSurveysEvent data, ICommonSession session) =>
        _net.ServerSendMessage(new MsgSurveyCatalog { Data = data }, session.Channel);

    private void Send(SurveyLibraryEvent data, ICommonSession session) =>
        _net.ServerSendMessage(new MsgSurveyLibrary { Data = data }, session.Channel);

    private void Send(PetitionResponseEvent data, ICommonSession session) =>
        _net.ServerSendMessage(new MsgSurveyPetitions { Data = data }, session.Channel);

    private void Send(SurveySubmissionResultEvent data, ICommonSession session) =>
        _net.ServerSendMessage(new MsgSurveySubmission { Data = data }, session.Channel);
}
