using System.Linq;
using Content.Client._Sunrise.Lobby;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client._Sunrise.Surveys.UI;
using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Client.Ghost;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Robust.Client.UserInterface;
using Content.Client.Lobby;
using Content.Client.Stylesheets;
using Content.Client.Tips;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.Ghost.Components;
using Robust.Client.Player;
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

    // Сколько открытое окно ждёт нового состояния игрока после выхода из лобби или потери призрака.
    // Запас рассчитан на медленную загрузку раунда: пока у игрока нет ни лобби, ни персонажа, окно никому не мешает.
    private static readonly TimeSpan TransitionGrace = TimeSpan.FromSeconds(30);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private JoinWindowQueueUIController _joinWindowQueue = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IPlayerManager _player = default!;

    [Dependency] private TippyUIController _tippy = default!;

    private SurveySource _source;
    private SurveySystem? _system;
    private GhostSystem? _ghost;
    private SunriseLobbyGui? _lobby;
    private SurveyWindow? _window;
    private readonly Dictionary<Guid, SurveyFormState> _drafts = new();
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
    private TimeSpan _resetAt;

    // Опросы доступны в лобби и призракам. Живой персонаж в раунде их не проходит.
    private bool CanUse => _lobby != null || (_ghost?.IsGhost ?? false);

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
            Leave();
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
        Leave();
    }

    private void OnEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
            Reset();
        UpdateButton();
    }

    // Конец раунда переносит призрака в лобби, а наблюдатель из лобби становится призраком.
    // Открытое окно с начатым опросом в такой момент не закрываем сразу: ждём, где окажется игрок.
    // Так же бережём предложение после раунда: сервер может прислать его раньше, чем клиент вернётся в лобби.
    private void Leave()
    {
        if (!_net.IsConnected || _window is not { IsOpen: true } && !_autoPending)
        {
            Reset();
            return;
        }

        _resetAt = _timing.RealTime + TransitionGrace;
    }

    private void Reset()
    {
        _joinWindowQueue.Cancel(JoinWindowId);
        _window?.Close();

        _window = null;
        if (_enabled && _net.IsConnected)
            SaveDrafts(_forms);
        else
            _drafts.Clear();
        _forms = [];
        _petitions = null;
        _autoPending = _opened = _loading = false;
        _sending = null;
        _nextRequest = _resetAt = TimeSpan.Zero;
    }

    private void UpdateButton()
    {
        if (_lobby != null)
            UpdateButton(_lobby.SurveysButton);
        if (UIManager.GetActiveUIWidgetOrNull<GhostGui>() is { } gui)
            UpdateButton(gui.SurveysButton);
    }

    internal void UpdateButton(Button button)
    {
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

    public void OpenManually() => OpenManually(SurveySource.Button);

    private bool CanShowReminder() => _enabled && _ghost?.IsGhost == true && _lobby == null &&
        _forms.Length > 0 && _window is not { IsOpen: true } && !_loading && _sending == null;

    private void OpenManually(SurveySource source)
    {
        if (!_enabled || _system == null || !CanUse)
            return;

        _joinWindowQueue.Cancel(JoinWindowId);

        if (_window is { IsOpen: true })
        {
            _window.FocusCurrent();
            return;
        }

        Open(source);
        Refresh();
    }

    private void Open(SurveySource source)
    {
        _source = source;
        _opened = true;
        _autoPending = false;
        if (_window == null)
        {
            // Окно создаём без регистрации в общем списке окон: выход из раунда закрывает все окна из списка,
            // а начатый призраком опрос должен пережить возврат в лобби.
            _window = new SurveyWindow();
            _window.RefreshRequested += () => Refresh(true);
            _window.Submitted += Submit;
            _window.FormStarted += id => _system?.Track(_source, id);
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
        if (!_enabled)
            return;

        // Каталог без запроса клиента только обновляет счётчик на кнопке.
        // Открытое окно, идущую загрузку и отправку он не трогает, чтобы не сбить начатый опрос.
        if (message.Passive || message.AutoOpen && _opened)
        {
            if (message.Result == SurveyResult.Success && !_loading && _sending == null && _window is not { IsOpen: true })
            {
                Apply(message);
                if (message.GhostReminder && CanShowReminder())
                    _tippy.ShowSurveyReminder(CanShowReminder, () => OpenManually(SurveySource.Ghost));
            }
            return;
        }

        if (!message.AutoOpen && !_loading)
            return;

        if (message.Result == SurveyResult.Success)
            Apply(message);

        if (message.AutoOpen)
        {
            _autoPending = message.Result == SurveyResult.Success && _forms.Length > 0;
            TryAutoOpen();
            return;
        }

        _loading = false;
        if (message.Result == SurveyResult.Success && _forms.Length > 0 && _window is { IsOpen: true })
            _system?.Track(_source);
        _window?.ShowCatalog(_forms, message.Result, refresh: _refresh, petitions: _petitions);
    }

    // После выхода в раунд каталог сбрасывается, а часть анкет может временно пропасть из выдачи.
    private void SaveDrafts(IEnumerable<SurveyFormState> forms)
    {
        foreach (var form in forms)
        {
            if (form.Definition.Kind == "playtest" && form.HasAnswers)
                _drafts[form.Definition.Id] = form;
        }
    }

    private static SurveyFormState RestoreForm(SurveyDefinition definition, SurveyFormState? draft)
    {
        var form = new SurveyFormState(definition);
        if (draft != null && draft.Definition.Kind == definition.Kind &&
            draft.Definition.Revision == definition.Revision)
        {
            form.Page = draft.Page;
            foreach (var question in definition.Questions)
                form.Set(question.Key, draft.Values(question.Key));
        }

        return form;
    }

    private void Apply(AvailableSurveysEvent message)
    {
        // Тихий каталог приходит без петиций: оставляем уже загруженные.
        _petitions = message.Petitions ?? _petitions;
        var old = _forms.ToDictionary(form => form.Definition.Id);
        var relevant = message.Relevant.ToHashSet();
        _forms = message.Surveys.Select(definition =>
        {
            if (!old.Remove(definition.Id, out var draft))
                _drafts.Remove(definition.Id, out draft);

            var form = RestoreForm(definition, draft);
            form.Relevant = relevant.Contains(definition.Id);
            return form;
        }).ToArray();
        SaveDrafts(old.Values);

        UpdateButton();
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

        Open(SurveySource.PostRound);
        _system?.Track(_source);
        _window!.ShowCatalog(_forms, SurveyResult.Success, petitions: _petitions, openFirst: true);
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
        if (_resetAt != TimeSpan.Zero)
        {
            // Игрок оказался в лобби или стал призраком — окно остаётся.
            // Живой персонаж, разрыв соединения или истёкшее ожидание — закрываем.
            if (CanUse)
            {
                _resetAt = TimeSpan.Zero;
                // Предложение рассчитано на лобби: наблюдателю оно не откроется, а к следующему лобби устареет.
                if (_lobby == null)
                {
                    _autoPending = false;
                    _joinWindowQueue.Cancel(JoinWindowId);
                }
            }
            else if (_player.LocalEntity != null || !_net.IsConnected || _timing.RealTime >= _resetAt)
            {
                Reset();
            }
        }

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
