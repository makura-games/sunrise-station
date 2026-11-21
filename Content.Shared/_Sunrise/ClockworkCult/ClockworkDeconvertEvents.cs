using Content.Shared._Sunrise.BloodCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.EntityEffects;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared._Sunrise.ClockworkCult;

[ByRefEvent]
public readonly record struct TryDeconvertClockworkCultistEvent(EntityUid Target);

public sealed partial class ClockworkDeconvertCultistEntityEffectSystem : EntityEffectSystem<ClockworkCultistComponent, DeconvertCultist>
{
    private const float DeconvertChance = 0.5f;
    private static readonly TimeSpan ParalyzeDuration = TimeSpan.FromSeconds(5f);

    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    protected override void Effect(Entity<ClockworkCultistComponent> entity, ref EntityEffectEvent<DeconvertCultist> args)
    {
        // Деконвертация и случайный бросок выполняются только на сервере во избежание рассинхрона.
        if (!_net.IsServer)
            return;

        if (!_random.Prob(DeconvertChance))
            return;

        var uid = entity.Owner;

        _stun.TryAddParalyzeDuration(uid, ParalyzeDuration);
        var targetName = Identity.Name(uid, EntityManager);
        _popup.PopupEntity(Loc.GetString("holy-water-started-converting", ("target", targetName)), uid);

        var ev = new TryDeconvertClockworkCultistEvent(uid);
        RaiseLocalEvent(uid, ref ev);
    }
}
