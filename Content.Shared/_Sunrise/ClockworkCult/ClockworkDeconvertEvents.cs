using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.EntityEffects;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.ClockworkCult;

[ByRefEvent]
public readonly record struct TryDeconvertClockworkCultistEvent(EntityUid Target);

public sealed partial class ClockworkDeconvertCultistEntityEffectSystem : EntityEffectSystem<ClockworkCultistComponent, ClockworkHolyWater>
{
    private static readonly TimeSpan ParalyzeDuration = TimeSpan.FromSeconds(5f);

    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    protected override void Effect(Entity<ClockworkCultistComponent> entity, ref EntityEffectEvent<ClockworkHolyWater> args)
    {
        // Деконвертация и случайный бросок выполняются только на сервере во избежание рассинхрона.
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        if (entity.Comp.LastHolyWaterExposure == now)
            return;

        if (entity.Comp.LastHolyWaterExposure is { } last && now - last <= TimeSpan.FromSeconds(3))
            entity.Comp.HolyWaterExposureSeconds += (float)(now - last).TotalSeconds;
        else
            entity.Comp.HolyWaterExposureSeconds = 1;
        entity.Comp.LastHolyWaterExposure = now;

        var uid = entity.Owner;
        if (entity.Comp.HolyWaterExposureSeconds >= 60 && !entity.Comp.HolyWaterSymptoms)
        {
            entity.Comp.HolyWaterSymptoms = true;
            _stun.TryAddParalyzeDuration(uid, TimeSpan.FromSeconds(1));
            _popup.PopupEntity(Loc.GetString("holy-water-started-converting", ("target", Identity.Name(uid, EntityManager))), uid);
        }

        if (entity.Comp.HolyWaterExposureSeconds < 150 || !_random.Prob(args.Effect.DeconvertChance))
            return;

        _stun.TryAddParalyzeDuration(uid, ParalyzeDuration);
        var targetName = Identity.Name(uid, EntityManager);
        _popup.PopupEntity(Loc.GetString("holy-water-started-converting", ("target", targetName)), uid);

        var ev = new TryDeconvertClockworkCultistEvent(uid);
        RaiseLocalEvent(uid, ref ev);
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<ClockworkCultistComponent>();
        while (query.MoveNext(out var uid, out var cultist))
        {
            if (Paused(uid) || cultist.LastHolyWaterExposure is not { } last ||
                _timing.CurTime - last <= TimeSpan.FromSeconds(3))
                continue;

            cultist.LastHolyWaterExposure = null;
            cultist.HolyWaterExposureSeconds = 0;
            cultist.HolyWaterSymptoms = false;
        }
    }
}

/// <summary>
/// Накопительное действие святой воды только на праведников Ратвара.
/// </summary>
public sealed partial class ClockworkHolyWater : EntityEffectBase<ClockworkHolyWater>
{
    /// <summary>
    /// Вероятность поздней попытки деконвертации за метаболический цикл.
    /// </summary>
    [DataField]
    public float DeconvertChance = 0.33f;

    public override string EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("entity-effect-guidebook-clockwork-holy-water");
}
