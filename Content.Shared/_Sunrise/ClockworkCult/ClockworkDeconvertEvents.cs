using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.EntityEffects;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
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
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    protected override void Effect(Entity<ClockworkCultistComponent> entity, ref EntityEffectEvent<ClockworkHolyWater> args)
    {
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        if (entity.Comp.LastHolyWaterExposure == now)
            return;

        var previous = entity.Comp.HolyWaterExposureSeconds;
        if (entity.Comp.LastHolyWaterExposure is { } last && now - last <= entity.Comp.ExposureResetDelay)
            entity.Comp.HolyWaterExposureSeconds += (float)(now - last).TotalSeconds;
        else
        {
            previous = 0;
            entity.Comp.HolyWaterSymptoms = false;
            entity.Comp.HolyWaterExposureSeconds = 1;
        }
        entity.Comp.LastHolyWaterExposure = now;

        var uid = entity.Owner;
        var exposure = entity.Comp.HolyWaterExposureSeconds;
        if (exposure >= args.Effect.SymptomsThreshold.TotalSeconds)
        {
            entity.Comp.HolyWaterSymptoms = true;
            if (_random.Prob(ChanceSince(args.Effect.SpeechChance, args.Effect.SymptomsThreshold, previous, exposure)))
                _status.TryUpdateStatusEffectDuration(uid, "StatusEffectRatvarianLanguage", args.Effect.SpeechDuration);
        }

        if (exposure < args.Effect.DeconvertThreshold.TotalSeconds ||
            !_random.Prob(ChanceSince(args.Effect.DeconvertChance, args.Effect.DeconvertThreshold, previous, exposure)))
            return;

        _stun.TryAddParalyzeDuration(uid, args.Effect.DeconvertParalyzeDuration);
        var targetName = Identity.Name(uid, EntityManager);
        _popup.PopupEntity(Loc.GetString("holy-water-started-converting", ("target", targetName)), uid);

        var ev = new TryDeconvertClockworkCultistEvent(uid);
        RaiseLocalEvent(uid, ref ev);
    }

    public static float ChanceSince(float chance, TimeSpan threshold, float previous, float current)
    {
        if (current < threshold.TotalSeconds || current <= previous)
            return 0;

        var seconds = previous < threshold.TotalSeconds
            ? 2 + current - (float) threshold.TotalSeconds
            : current - previous;
        return 1f - MathF.Pow(1f - chance, seconds / 2f);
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

    /// <summary>Вероятность ратварской речи за две секунды воздействия.</summary>
    [DataField]
    public float SpeechChance = 0.05f;

    [DataField]
    public TimeSpan SpeechDuration = TimeSpan.FromSeconds(10);

    /// <summary>Паралич при деконверсии.</summary>
    [DataField]
    public TimeSpan DeconvertParalyzeDuration = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Вероятность поздней попытки деконвертации за две секунды.
    /// </summary>
    [DataField]
    public float DeconvertChance = 0.33f;

    public override string EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("entity-effect-guidebook-clockwork-holy-water");
}
