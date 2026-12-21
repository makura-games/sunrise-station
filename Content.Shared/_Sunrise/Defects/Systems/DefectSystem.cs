using Content.Shared.Defects.Components;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared.Defects.Systems;

/// <summary>
/// Rolls DefectComponent.Prob for each defect on entities with RandomDefectsComponent
/// at MapInit, removing defects that fail. Then updates the entity name and description
/// to reflect surviving defects (name prefix by count, description suffix listing labels).
///
/// Name prefix by defect count:
///   0 defects ? "Like New"
///   1 defect  ? "Used"
///   2 defects ? "Worn"
///   3+ defects ? "Rusty"
/// </summary>
public sealed partial class DefectSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _metaData = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RandomDefectsComponent, MapInitEvent>(OnMapInit);
    }

    /// <summary>
    /// Возвращает множитель силы дефектов для предмета.
    /// </summary>
    public float GetDefectSeverityMultiplier(EntityUid uid)
    {
        return TryComp<RandomDefectsComponent>(uid, out var defects)
            ? MathF.Max(0f, defects.DefectSeverityMultiplier)
            : 1f;
    }

    private void OnMapInit(Entity<RandomDefectsComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient)
            return;

        // Roll for each possible defect
        var toRemove = new List<Type>();
        foreach (var comp in AllComps(ent.Owner))
        {
            // Grab all the defects components
            if (comp is not DefectComponent defect)
                continue;

            var chance = Math.Clamp(defect.Prob * MathF.Max(0f, ent.Comp.DefectChanceMultiplier), 0f, 1f);
            if (!_random.Prob(chance))
                toRemove.Add(comp.GetType());
        }
        foreach (var type in toRemove)
            RemComp(ent.Owner, type);

        if (!ent.Comp.UpdateEntityMetadata)
            return;

        // Collect surviving defect labels for naming.
        var labels = new List<string>();
        foreach (var comp in AllComps(ent.Owner))
        {
            if (comp is DefectComponent defect && !defect.Hide && !string.IsNullOrEmpty(defect.DefectLabel))
                labels.Add(Loc.GetString(defect.DefectLabel));
        }

        var prefix = labels.Count switch
        {
            0 => "defect-name-like-new",
            1 => "defect-name-used",
            2 => "defect-name-worn",
            _ => "defect-name-rusty"
        };

        var meta = MetaData(ent.Owner);
        _metaData.SetEntityName(ent.Owner, Loc.GetString(prefix, ("entity", ent.Owner)), meta);

        if (labels.Count > 0)
        {
            var defectLine = Loc.GetString("defect-description-with-labels.defects",
                ("labels", string.Join(", ", labels)));
            var description = $"{meta.EntityDescription}\n\n{defectLine}";
            _metaData.SetEntityDescription(ent.Owner, description, meta);
        }
    }
}
