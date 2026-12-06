using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Examine;
using Content.Shared.Wires;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Предсказанный осмотр сущностей Заводного культа Ратвара (когскараб и интеграционная шестерня в ЛКП).
/// </summary>
public sealed partial class ClockworkExamineSystem : EntitySystem
{
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<WiresPanelComponent> _panelQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CogscarabComponent, ExaminedEvent>(OnCogscarabExamined);
        SubscribeLocalEvent<IntegrationCogApcComponent, ExaminedEvent>(OnCogApcExamined);
    }

    private void OnCogscarabExamined(Entity<CogscarabComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var seconds = (int) MathF.Ceiling(ent.Comp.WindUpSeconds);
        var percent = ent.Comp.MaxWindUpSeconds > 0f
            ? (int) MathF.Round(ent.Comp.WindUpSeconds / ent.Comp.MaxWindUpSeconds * 100f)
            : 0;
        args.PushMarkup(Loc.GetString("clockwork-cogscarab-examine-windup", ("seconds", seconds), ("percent", percent)));
    }

    private void OnCogApcExamined(Entity<IntegrationCogApcComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _panelQuery.TryGetComponent(ent.Owner, out var panel) && panel.Open)
            args.PushMarkup(Loc.GetString("clockwork-integration-cog-examined-open"));

        if (_cultistQuery.HasComponent(args.Examiner))
            args.PushMarkup(Loc.GetString("clockwork-integration-cog-examined-cultist"));
    }
}
