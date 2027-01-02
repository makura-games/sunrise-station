using Content.Server.Medical.Components;

namespace Content.Server.Medical.Components;

public sealed partial class HealthAnalyzerComponent
{
    /* Расширение компонента анализатора здоровья для поддержки продвинутого сканирования реагентов. */

    /// <summary>
    /// Определяет, способен ли анализатор отображать посторонние химические вещества и медикаменты в кровотоке пациента.
    /// </summary>
    [DataField]
    public bool ShowReagents;
}
