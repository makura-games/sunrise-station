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

        if (entity.Comp.LastHolyWaterExposure is { } last && now - last <= entity.Comp.ExposureResetDelay)
            entity.Comp.HolyWaterExposureSeconds += (float)(now - last).TotalSeconds;
        else
            // Первый вызов соответствует одному секундному метаболическому циклу.
            entity.Comp.HolyWaterExposureSeconds = 1;
        entity.Comp.LastHolyWaterExposure = now;

        var uid = entity.Owner;
        if (entity.Comp.HolyWaterExposureSeconds >= args.Effect.SymptomsThreshold.TotalSeconds && !entity.Comp.HolyWaterSymptoms)
        {
            entity.Comp.HolyWaterSymptoms = true;
            _stun.TryAddParalyzeDuration(uid, args.Effect.SymptomsParalyzeDuration);
            _popup.PopupEntity(Loc.GetString("holy-water-started-converting", ("target", Identity.Name(uid, EntityManager))), uid);
        }

        if (entity.Comp.HolyWaterExposureSeconds < args.Effect.DeconvertThreshold.TotalSeconds || !_random.Prob(args.Effect.DeconvertChance))
            return;

        _stun.TryAddParalyzeDuration(uid, args.Effect.DeconvertParalyzeDuration);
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
                _timing.CurTime - last <= cultist.ExposureResetDelay)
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
    /// <summary>Накопленное воздействие до симптомов.</summary>
    [DataField]
    public TimeSpan SymptomsThreshold = TimeSpan.FromSeconds(60);

    /// <summary>Накопленное воздействие до деконверсии.</summary>
    [DataField]
    public TimeSpan DeconvertThreshold = TimeSpan.FromSeconds(150);

    /// <summary>Паралич при первых симптомах.</summary>
    [DataField]
    public TimeSpan SymptomsParalyzeDuration = TimeSpan.FromSeconds(1);

    /// <summary>Паралич при деконверсии.</summary>
    [DataField]
    public TimeSpan DeconvertParalyzeDuration = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Вероятность поздней попытки деконвертации за метаболический цикл.
    /// </summary>
    [DataField]
    public float DeconvertChance = 0.33f;

    public override string EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("entity-effect-guidebook-clockwork-holy-water");
}
