using System.Linq;
using Content.Client._Sunrise.Lobby;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client._Sunrise.Surveys.UI;
using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Client.Ghost;
using Content.Client.Lobby;
using Content.Client.Stylesheets;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.Ghost.Components;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Vars = Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars;

namespace Content.Client._Sunrise.Surveys;

public sealed partial class SurveyUIController : UIController, IOnSystemChanged<SurveySystem>,
    IOnSystemChanged<GhostSystem>,
    IOnStateEntered<SunriseLobbyState>, IOnStateExited<SunriseLobbyState>
{
    private const string JoinWindowId = "sunrise-surveys";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private JoinWindowQueueUIController _joinWindowQueue = default!;
    [Dependency] private IClientNetManager _net = default!;

    private SurveySystem? _system;
    private GhostSystem? _ghost;
    private SunriseLobbyGui? _lobby;
    private SurveyWindow? _window;
    private SurveyFormState[] _forms = [];
    private bool _enabled;
    private bool _autoPending;
    private bool _opened;
    private bool _loading;
    private bool _refresh;
    private PetitionPage? _petitions;
    private Guid? _sending;
    private TimeSpan _deadline;
    private TimeSpan _nextRequest;

    public override void Initialize()
    {
        base.Initialize();
        _net.RegisterNetMessage<MsgSurveyCatalog>(message => _system?.Receive(message.Data), NetMessageAccept.Client);
        _net.RegisterNetMessage<MsgSurveyLibrary>(message => _system?.Receive(message.Data), NetMessageAccept.Client);
        _net.RegisterNetMessage<MsgSurveyPetitions>(message => _system?.Receive(message.Data), NetMessageAccept.Client);
        _net.RegisterNetMessage<MsgSurveySubmission>(message => _system?.Receive(message.Data), NetMessageAccept.Client);
    }

    public void OnSystemLoaded(SurveySystem system)
    {
        _system = system;
        system.PetitionsReceived += OnPetitions;
        system.LibraryReceived += OnLibrary;
        system.CatalogReceived += OnCatalog;
        system.ResultReceived += OnResult;
        _cfg.OnValueChanged(Vars.SurveysEnabled, OnEnabled, true);
    }

    public void OnSystemUnloaded(SurveySystem system)
    {
        system.PetitionsReceived -= OnPetitions;
        system.LibraryReceived -= OnLibrary;
        system.CatalogReceived -= OnCatalog;
        system.ResultReceived -= OnResult;
        _cfg.UnsubValueChanged(Vars.SurveysEnabled, OnEnabled);
        _system = null;
        OnEnabled(false);
    }

    public void OnSystemLoaded(GhostSystem system)
    {
        _ghost = system;
        system.PlayerDetached += OnGhostLeft;
        system.PlayerRemoved += OnGhostRemoved;
    }

    public void OnSystemUnloaded(GhostSystem system)
    {
        system.PlayerDetached -= OnGhostLeft;
        system.PlayerRemoved -= OnGhostRemoved;
        _ghost = null;
    }

    private void OnGhostRemoved(GhostComponent component) => OnGhostLeft();

    private void OnGhostLeft()
    {
        if (_lobby == null)
            Reset();
    }

    public void OnStateEntered(SunriseLobbyState state)
    {
        _lobby = state.Lobby ?? UIManager.ActiveScreen as SunriseLobbyGui;
        if (_lobby == null)
            return;

        _lobby.SurveysButton.OnPressed += OnPressed;
        UpdateButton();
        TryAutoOpen();
    }

    public void OnStateExited(SunriseLobbyState state)
    {
        if (_lobby != null)
            _lobby.SurveysButton.OnPressed -= OnPressed;
        _lobby = null;
        Reset();
    }

    private void OnEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
            Reset();
        UpdateButton();
    }

    private void Reset()
    {
        _joinWindowQueue.Cancel(JoinWindowId);
        _window?.Close();

        _window = null;
        _forms = [];
        _petitions = null;
        _autoPending = _opened = _loading = false;
        _sending = null;
        _nextRequest = TimeSpan.Zero;
    }

    private void UpdateButton()
    {
        if (_lobby == null)
            return;
        var button = _lobby.SurveysButton;
        button.Visible = _enabled;
        if (_forms.Length > 0)
            button.AddStyleClass(StyleClass.Negative);
        else
            button.RemoveStyleClass(StyleClass.Negative);

        button.Text = _forms.Length == 0
            ? Loc.GetString("sunrise-surveys-title")
            : Loc.GetString("sunrise-surveys-button", ("count", _forms.Length));
    }

    private void OnPressed(BaseButton.ButtonEventArgs args) => OpenManually();

    public void OpenManually()
    {
        if (!_enabled || _system == null || (_lobby == null && !(_ghost?.IsGhost ?? false)))
            return;

        _joinWindowQueue.Cancel(JoinWindowId);

        if (_window is { IsOpen: true })
        {
            _window.FocusCurrent();
            return;
        }

        Open();
        Refresh();
    }

    private void Open()
    {
        _opened = true;
        _autoPending = false;
        if (_window == null)
        {
            _window = UIManager.CreateWindow<SurveyWindow>();
            _window.RefreshRequested += () => Refresh(true);
            _window.Submitted += Submit;
            _window.PetitionsRequested += request => _system?.Petitions(request);
            _window.LibraryRequested += id => _system?.Library(id, SurveyWindow.Locale);
        }

        // При увеличенном масштабе интерфейса футер должен оставаться в пределах экрана.
        var viewport = UIManager.WindowRoot.Size;
        if (viewport.X > 0 && viewport.Y > 0)
            _window.MaxSize = new(Math.Max(540, viewport.X - 20), Math.Max(370, viewport.Y - 20));

        _window.OpenCentered();
    }

    private void OnPetitions(PetitionResponseEvent response) => _window?.ShowPetitions(response);

    private void OnLibrary(SurveyLibraryEvent response) => _window?.ShowLibrary(response);

    private void Refresh(bool force = false)
    {
        if (_system == null || _window == null || _loading || _sending != null || force && _timing.RealTime < _nextRequest)
            return;

        _loading = true;
        _refresh = force;
        if (force)
        {
            _nextRequest = _timing.RealTime + RequestSurveysEvent.RefreshDelay;
            _window.SetRefreshCooldown(RequestSurveysEvent.RefreshDelay);
        }
        _deadline = _timing.RealTime + TimeSpan.FromSeconds(20);
        if (force)
            _window.BeginRefresh();
        else
            _window.ShowLoading();
        _system.Request(force);
    }

    private void OnCatalog(AvailableSurveysEvent message)
    {
        if (!_enabled || (message.AutoOpen ? _opened : !_loading))
            return;

        if (message.Result == SurveyResult.Success)
        {
            _petitions = message.Petitions;
            var old = _forms.ToDictionary(f => (f.Definition.Id, f.Definition.Revision));
            _forms = message.Surveys.Select(f => old.GetValueOrDefault((f.Id, f.Revision)) ?? new SurveyFormState(f)).ToArray();
            UpdateButton();
        }

        if (message.AutoOpen)
        {
            _autoPending = message.Result == SurveyResult.Success && _forms.Length > 0;
            TryAutoOpen();
            return;
        }

        _loading = false;
        _window?.ShowCatalog(_forms, message.Result, refresh: _refresh, petitions: _petitions);
    }

    private void TryAutoOpen()
    {
        if (!_autoPending || !_enabled || _opened || _forms.Length == 0)
            return;

        _joinWindowQueue.EnqueueWindow(
            JoinWindowId,
            TryOpenQueuedSurvey,
            JoinWindowPriority.Surveys,
            JoinWindowScope.Lobby);
    }

    private BaseWindow? TryOpenQueuedSurvey()
    {
        if (!_autoPending || !_enabled || _opened || _lobby == null || _forms.Length == 0)
            return null;

        Open();
        _window!.ShowCatalog(_forms, SurveyResult.Success, petitions: _petitions);
        return _window;
    }

    private void Submit(SubmitSurveyEvent message)
    {
        if (_system == null || _sending != null)
            return;

        _sending = message.SurveyId;
        _deadline = _timing.RealTime + TimeSpan.FromSeconds(65);
        _system.Submit(message);
    }

    private void OnResult(SurveySubmissionResultEvent receipt)
    {
        if (_sending != receipt.SurveyId)
            return;

        _sending = null;
        if (receipt.Result is SurveyResult.Success or SurveyResult.AlreadySubmitted or SurveyResult.Closed
            or SurveyResult.RevisionMismatch or SurveyResult.InsufficientPlaytime)
        {
            _forms = _forms.Where(f => f.Definition.Id != receipt.SurveyId).ToArray();
            UpdateButton();
        }

        _window?.ShowResult(receipt, _forms);
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (_nextRequest != TimeSpan.Zero)
        {
            var remaining = _nextRequest - _timing.RealTime;
            if (remaining <= TimeSpan.Zero)
                _nextRequest = TimeSpan.Zero;
            _window?.SetRefreshCooldown(remaining);
        }

        if ((!_loading && _sending == null) || _timing.RealTime < _deadline)
            return;

        if (_sending is { } id)
            OnResult(new SurveySubmissionResultEvent(id, SurveyResult.Unavailable, []));
        else
            OnCatalog(new AvailableSurveysEvent([], false, SurveyResult.Unavailable));
    }
}
