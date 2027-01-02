using Content.Shared._Sunrise.Surveys;

namespace Content.Server._Sunrise.Surveys;

/// <summary>
/// Контекст одного раунда для привязки опросов: кем играл каждый игрок, какой шёл режим
/// и какие игровые правила запускались.
/// </summary>
/// <remarks>
/// Хранит готовые строки условий, поэтому сопоставление с опросом не обращается к игровому миру
/// и остаётся верным после очистки раунда.
/// </remarks>
public sealed class SurveyRoundContext
{
    public const string Job = "job";
    public const string Department = "department";
    public const string Antag = "antag";
    public const string Preset = "preset";
    public const string Rule = "rule";

    private const int MaxIdLength = 64;

    private readonly Dictionary<Guid, HashSet<string>> _players = new();
    // Режимы и правила раунда: они общие для всех его участников.
    private readonly HashSet<string> _common = [];

    /// <summary>
    /// Раунд завершён. До этого режим и правила не учитываются: иначе подборка опросов
    /// раскрыла бы скрытый режим призраку, который ещё может вернуться в раунд.
    /// </summary>
    public bool Finished { get; set; }

    /// <summary>В раунде не было ни одного участника.</summary>
    public bool Empty => _players.Count == 0;

    /// <summary>Собирает условие в том виде, в котором оно записано в опросе.</summary>
    public static string Key(string type, string id) => $"{type}:{id}";

    /// <summary>
    /// Разбирает условие вида <c>тип:ID</c>. Незнакомый тип и пустой или слишком длинный ID отклоняются.
    /// </summary>
    public static bool TryParse(string? value, out string type, out string id)
    {
        type = id = "";
        if (value == null)
            return false;

        var separator = value.IndexOf(':');
        if (separator <= 0)
            return false;

        type = value[..separator];
        id = value[(separator + 1)..];
        return type is Job or Department or Antag or Preset or Rule && id.Length is > 0 and <= MaxIdLength;
    }

    /// <summary>Участвовал ли игрок в раунде, пусть даже без должности.</summary>
    public bool Has(Guid user) => _players.ContainsKey(user);

    /// <summary>Отмечает участие игрока в раунде.</summary>
    public void AddPlayer(Guid user) => _players.TryAdd(user, []);

    /// <summary>Запоминает должность, отдел или роль антагониста игрока.</summary>
    public void Add(Guid user, string type, string id)
    {
        if (!_players.TryGetValue(user, out var own))
            _players[user] = own = [];

        own.Add(Key(type, id));
    }

    /// <summary>
    /// Запоминает режим раунда. Их может быть несколько: назначенный на раунд и тот, что выбрало правило Secret.
    /// </summary>
    public void AddPreset(string id) => _common.Add(Key(Preset, id));

    /// <summary>Запоминает запущенное игровое правило: главное правило режима или событие раунда.</summary>
    public void AddRule(string id) => _common.Add(Key(Rule, id));

    /// <summary>
    /// Подходит ли опрос игроку по этому раунду. Достаточно совпадения одного условия.
    /// </summary>
    /// <remarks>Режим и правила раунда засчитываются только его участникам: остальные их не застали.</remarks>
    public bool Matches(Guid user, SurveyDefinition form)
    {
        if (form.Contexts.Length == 0 || !_players.TryGetValue(user, out var own))
            return false;

        foreach (var context in form.Contexts)
        {
            if (own.Contains(context) || Finished && _common.Contains(context))
                return true;
        }

        return false;
    }
}
