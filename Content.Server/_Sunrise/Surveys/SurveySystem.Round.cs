using System.Linq;
using Content.Server._Sunrise.GameTicking.Events;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Surveys;

public sealed partial class SurveySystem
{
    /*
     * Привязка опросов к раунду: запоминает должности, роли антагонистов, режим и запущенные игровые правила,
     * чтобы подходящие опросы шли в списке первыми.
     */
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    // GameTicker помечает так правила, которые добавлены, но ещё не запущены.
    private const string PendingRule = " (Pending)";

    // Идущий раунд. Призраки получают подбор по нему, не дожидаясь конца раунда.
    private SurveyRoundContext _round = new();
    // Последний завершённый раунд. По нему подбираются опросы в лобби.
    private SurveyRoundContext? _finished;
    private string[] _unknownContexts = [];

    private void InitializeRound()
    {
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<SecretPresetSelectedEvent>(OnSecretPresetSelected);
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        var user = ev.Player.UserId.UserId;
        _round.AddPlayer(user);
        // Должность запоминаем при появлении: к концу раунда игрок может уйти в криосон или сменить тело.
        if (ev.JobId is { } job)
            AddJob(user, job);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.PostRound)
            return;

        // Роли, режим и правила читаем до очистки раунда: после неё разумы удалены, режим сброшен, а список правил пуст.
        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var uid, out var mind))
        {
            if ((mind.UserId ?? mind.OriginalOwnerUserId) is { } user)
                AddRoles(user.UserId, (uid, mind));
        }

        CollectRound();
    }

    // Secret подставляет правила выбранного режима, но текущим режимом раунда его не делает.
    // Узнать выбор позже неоткуда, поэтому запоминаем его сразу.
    private void OnSecretPresetSelected(ref SecretPresetSelectedEvent ev)
    {
        _round.AddPreset(ev.Preset);
    }

    /// <summary>Подходит ли опрос игроку по контексту раунда прямо сейчас. Нужен для диагностики и тестов.</summary>
    internal bool IsRelevant(ICommonSession session, SurveyDefinition form) =>
        RoundFor(session) is { } round && round.Matches(session.UserId.UserId, form);

    // Завершённый раунд становится контекстом для лобби. Перезапуск без участников его не затирает,
    // но собранные правила всё равно сбрасывает, чтобы они не перешли в следующий раунд.
    private void FinishRound()
    {
        if (!_round.Empty)
            _finished = _round;

        _round = new SurveyRoundContext();
    }

    /// <summary>
    /// Раунд, по которому подбираются опросы игроку: идущий, если игрок в нём участвует, иначе последний завершённый.
    /// </summary>
    private SurveyRoundContext? RoundFor(ICommonSession session)
    {
        var user = session.UserId.UserId;
        if (!InLobby(session))
        {
            _round.AddPlayer(user);
            if (_minds.TryGetMind(session.UserId, out var mindId, out var mind))
                AddRoles(user, (mindId.Value, mind));
        }

        if (!_round.Has(user))
            return _finished;

        CollectRound();
        return _round;
    }

    // Режим и правила общие для всех участников раунда.
    private void CollectRound()
    {
        if (_ticker.CurrentPreset is { } preset)
            _round.AddPreset(preset.ID);

        foreach (var (_, rule) in _ticker.AllPreviousGameRules)
        {
            if (!rule.EndsWith(PendingRule, StringComparison.Ordinal))
                _round.AddRule(rule);
        }
    }

    private void AddRoles(Guid user, Entity<MindComponent> mind)
    {
        _round.AddPlayer(user);
        foreach (var role in mind.Comp.MindRoleContainer.ContainedEntities)
        {
            if (!TryComp<MindRoleComponent>(role, out var comp))
                continue;

            if (comp.AntagPrototype is { } antag)
                _round.Add(user, SurveyRoundContext.Antag, antag.Id);
            if (comp.JobPrototype is { } job)
                AddJob(user, job.Id);
        }
    }

    private void AddJob(Guid user, string job)
    {
        _round.Add(user, SurveyRoundContext.Job, job);
        if (!_jobs.TryGetAllDepartments(job, out var departments))
            return;

        foreach (var department in departments)
        {
            _round.Add(user, SurveyRoundContext.Department, department.ID);
        }
    }

    // Сайт не сверяет ID условий с прототипами этой сборки. Незнакомый ID опрос не ломает, но привязка молча не сработает.
    private void CheckContexts(SurveyCatalog catalog)
    {
        _unknownContexts = catalog.Forms.SelectMany(f => f.Contexts).Distinct().Where(c => !KnownContext(c)).ToArray();
        if (_unknownContexts.Length > 0)
            Log.Warning("Survey round contexts refer to unknown prototypes: {Contexts}", string.Join(", ", _unknownContexts));
    }

    private bool KnownContext(string context)
    {
        if (!SurveyRoundContext.TryParse(context, out var type, out var id))
            return false;

        return type switch
        {
            SurveyRoundContext.Job => _prototypes.HasIndex<JobPrototype>(id),
            SurveyRoundContext.Department => _prototypes.HasIndex<DepartmentPrototype>(id),
            SurveyRoundContext.Antag => _prototypes.HasIndex<AntagPrototype>(id),
            SurveyRoundContext.Preset => _prototypes.HasIndex<GamePresetPrototype>(id),
            _ => _prototypes.TryIndex<EntityPrototype>(id, out var rule) &&
                 rule.TryComp<GameRuleComponent>(out _, _factory),
        };
    }
}
