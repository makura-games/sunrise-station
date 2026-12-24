using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Scenarios;

/// <summary>
/// Сценарий раунда: где проходит смена и какие роли в ней есть.
/// Карты, режимы и правила лежат в серверном прототипе scenarioRound с тем же ID.
/// </summary>
[Prototype]
public sealed partial class ScenarioPrototype : IPrototype
{
    /// <summary>
    /// Обычная станция: карты и режимы из настроек сервера, основные приоритеты ролей.
    /// </summary>
    public static readonly ProtoId<ScenarioPrototype> OrdinaryStation = "SunriseStation";

    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>
    /// Цвет названия в лобби.
    /// </summary>
    [DataField]
    public Color Color = Color.White;

    /// <summary>
    /// Порядок в редакторе персонажа и в голосовании.
    /// </summary>
    [DataField]
    public int Order;

    /// <summary>
    /// Предлагать ли сценарий в голосовании. Обычная станция есть в нём всегда.
    /// </summary>
    [DataField]
    public bool Votable = true;

    /// <summary>
    /// Отделы, все роли которых есть в сценарии. Если пусты и отделы, и <see cref="Jobs"/>, разрешены все роли.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<DepartmentPrototype>> Departments = new();

    /// <summary>
    /// Отдельные роли сверх ролей из <see cref="Departments"/>.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<JobPrototype>> Jobs = new();

    /// <summary>
    /// Роли, которых в сценарии нет, даже если их отдел разрешён.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<JobPrototype>> ExcludedJobs = new();

    /// <summary>
    /// Особые роли сценария. В остальных, включая обычную станцию, они скрыты, если не названы там в <see cref="Jobs"/>.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<JobPrototype>> ExclusiveJobs = new();

    /// <summary>
    /// Есть ли у сценария отдельный набор приоритетов ролей. Обычная станция пользуется основными.
    /// </summary>
    public bool HasOwnPriorities => ID != OrdinaryStation;

    /// <summary>
    /// Проверяет, есть ли роль в сценарии.
    /// </summary>
    public bool AllowsJob(ProtoId<JobPrototype> job, IPrototypeManager prototype)
    {
        if (ExcludedJobs.Contains(job))
            return false;

        if (Jobs.Contains(job) || ExclusiveJobs.Contains(job))
            return true;

        if (IsForeignJob(job, ID, prototype))
            return false;

        if (Departments.Count == 0 && Jobs.Count == 0)
            return true;

        foreach (var departmentId in Departments)
        {
            if (prototype.TryIndex(departmentId, out var department) && department.Roles.Contains(job))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Проверяет, что роль есть только в других сценариях. Роль, которую сценарий исключил сам, чужой не считается.
    /// </summary>
    public static bool IsForeignJob(
        ProtoId<JobPrototype> job,
        ProtoId<ScenarioPrototype> current,
        IPrototypeManager prototype)
    {
        if (prototype.TryIndex(current, out var own) && (own.Jobs.Contains(job) || own.ExclusiveJobs.Contains(job)))
            return false;

        foreach (var scenario in prototype.EnumeratePrototypes<ScenarioPrototype>())
        {
            if (scenario.ExclusiveJobs.Contains(job))
                return true;
        }

        return false;
    }
}
