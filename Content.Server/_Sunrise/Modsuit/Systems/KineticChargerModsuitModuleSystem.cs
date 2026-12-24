using Content.Server._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Gravity;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Modsuit.Systems;

/// <summary>
/// Переводит шаги владельца костюма в заряд его ядра.
/// </summary>
public sealed partial class KineticChargerModsuitModuleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<KineticChargerModsuitModuleComponent, ModsuitModuleDisabledEvent>(OnDisabled);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<KineticChargerModsuitModuleComponent, ModsuitModuleComponent>();
        while (query.MoveNext(out var uid, out var charger, out var module))
        {
            if (!module.Enabled || _timing.CurTime < charger.NextUpdate)
                continue;

            charger.NextUpdate = _timing.CurTime + charger.UpdateInterval;

            if (_modsuit.TryGetModsuit((uid, module), out var modsuit) && modsuit.Value.Comp.Wearer is { } wearer)
                ChargeFromSteps((uid, charger), modsuit.Value, wearer);
        }
    }

    private void OnDisabled(Entity<KineticChargerModsuitModuleComponent> ent, ref ModsuitModuleDisabledEvent args)
    {
        ent.Comp.LastCoordinates = null;
    }

    private void ChargeFromSteps(
        Entity<KineticChargerModsuitModuleComponent> ent,
        Entity<ModsuitComponent> modsuit,
        EntityUid wearer)
    {
        var current = Transform(wearer).Coordinates;
        var last = ent.Comp.LastCoordinates;
        ent.Comp.LastCoordinates = current;

        // Полёт в невесомости и поездка на чём-либо суставы не сгибают.
        if (last == null || last.Value.EntityId != current.EntityId || _gravity.IsWeightless(wearer))
            return;

        var distance = (current.Position - last.Value.Position).Length();
        if (distance > 0f && distance <= ent.Comp.MaxDistance)
            _modsuit.ChangeCharge(modsuit, distance * ent.Comp.ChargePerTile);
    }
}
