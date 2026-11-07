using Content.Shared._Sunrise.BloodCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.EntityEffects;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Stunnable;

namespace Content.Shared._Sunrise.ClockworkCult;

[ByRefEvent]
public readonly record struct TryDeconvertClockworkCultistEvent(EntityUid Target);

public sealed partial class ClockworkDeconvertCultistEntityEffectSystem : EntityEffectSystem<ClockworkCultistComponent, DeconvertCultist>
{
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    protected override void Effect(Entity<ClockworkCultistComponent> entity, ref EntityEffectEvent<DeconvertCultist> args)
    {
        var uid = entity.Owner;

        var random = new System.Random();
        if (random.Next(1, 101) > 50)
            return;

        _stun.TryAddParalyzeDuration(uid, TimeSpan.FromSeconds(5f));
        var targetName = Identity.Name(uid, EntityManager);
        _popup.PopupEntity(Loc.GetString("holy-water-started-converting", ("target", targetName)), uid);

        var ev = new TryDeconvertClockworkCultistEvent(uid);
        RaiseLocalEvent(uid, ref ev);
    }
}
