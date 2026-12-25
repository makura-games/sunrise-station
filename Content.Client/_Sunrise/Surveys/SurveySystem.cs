using Content.Shared._Sunrise.Surveys;

namespace Content.Client._Sunrise.Surveys;

public sealed class SurveySystem : EntitySystem
{
    public event Action<PetitionResponseEvent>? PetitionsReceived;
    public event Action<SurveyLibraryEvent>? LibraryReceived;
    public event Action<AvailableSurveysEvent>? CatalogReceived;
    public event Action<SurveySubmissionResultEvent>? ResultReceived;

    internal void Receive(PetitionResponseEvent message) => PetitionsReceived?.Invoke(message);
    internal void Receive(SurveyLibraryEvent message) => LibraryReceived?.Invoke(message);
    internal void Receive(AvailableSurveysEvent message) => CatalogReceived?.Invoke(message);
    internal void Receive(SurveySubmissionResultEvent message) => ResultReceived?.Invoke(message);

    public void Petitions(PetitionRequestEvent request) => RaiseNetworkEvent(request);

    public void Library(Guid? id, string locale) => RaiseNetworkEvent(new RequestSurveyLibraryEvent(id, locale));

    public void Request(bool refresh = false) => RaiseNetworkEvent(new RequestSurveysEvent(refresh));

    public void Track(SurveySource source, Guid? started = null) =>
        RaiseNetworkEvent(new SurveyInteractionEvent(source, started));

    public void Submit(SubmitSurveyEvent message) => RaiseNetworkEvent(message);
}
