using Content.Shared.Defects.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared.Weapons.Ranged.Systems;

/// <summary>
/// Применяет случайный множитель скорострельности слабой возвратной пружины.
/// Чем выше выбранная скорострельность, тем выше гарантированный шанс клина.
/// </summary>
public sealed partial class WeakRecoilSpringDefectSystem : EntitySystem
{
       [Dependency] private IRobustRandom _random = default!;
       [Dependency] private INetManager _net = default!;
       [Dependency] private SharedGunSystem _gun = default!;
       [Dependency] private DefectSystem _defectSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WeakRecoilSpringDefectComponent, MapInitEvent>(OnMapInit,
            after: new[] { typeof(DefectSystem) });
        SubscribeLocalEvent<WeakRecoilSpringDefectComponent, GunRefreshModifiersEvent>(OnRefreshModifiers);
    }

    private void OnMapInit(Entity<WeakRecoilSpringDefectComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient || !TryComp<GunComponent>(ent.Owner, out _))
            return;

        var defect = ent.Comp;
           var severity = _defectSystem.GetDefectSeverityMultiplier(ent.Owner);
           var minMultiplier = 1f + (MathF.Min(defect.MinFireRateMultiplier, defect.MaxFireRateMultiplier) - 1f) * severity;
           var maxMultiplier = 1f + (MathF.Max(defect.MinFireRateMultiplier, defect.MaxFireRateMultiplier) - 1f) * severity;
        defect.FireRateMultiplier = _random.NextFloat(minMultiplier, maxMultiplier);

        var normalized = maxMultiplier > minMultiplier
            ? (defect.FireRateMultiplier - minMultiplier) / (maxMultiplier - minMultiplier)
            : 0.5f;
        normalized = Math.Clamp(normalized, 0f, 1f);

        var minJamChance = MathF.Min(defect.MinJamChance, defect.MaxJamChance);
        var maxJamChance = MathF.Max(defect.MinJamChance, defect.MaxJamChance);
           var springJamChance = (minJamChance + (maxJamChance - minJamChance) * normalized) * severity;

        // Даже без отдельного дефекта затвора слабая пружина должна периодически клинить.
        var jam = EnsureComp<GunJamDefectComponent>(ent.Owner);
        jam.Prob = 1f;
        jam.JamChance = MathF.Max(jam.JamChance, springJamChance);

        Dirty(ent, defect);
        Dirty(ent.Owner, jam);
        _gun.RefreshModifiers(ent.Owner);
    }

    private void OnRefreshModifiers(Entity<WeakRecoilSpringDefectComponent> ent,
        ref GunRefreshModifiersEvent args)
    {
        if (ent.Comp.FireRateMultiplier <= 0f)
            return;

        args.FireRate *= ent.Comp.FireRateMultiplier;
    }
}
