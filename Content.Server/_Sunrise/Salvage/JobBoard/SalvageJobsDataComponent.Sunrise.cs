using Content.Shared.Radio;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.Salvage.JobBoard;

public sealed partial class SalvageJobsDataComponent
{
    /// <summary>
    /// Ключ локализации сообщения о повышении ранга.
    /// </summary>
    [DataField]
    public LocId RankUpAnnouncement = "job-board-radio-announce";

    /// <summary>
    /// Радиоканал для сообщения о повышении ранга.
    /// </summary>
    [DataField]
    public ProtoId<RadioChannelPrototype> RankUpChannel = "Supply";
}
