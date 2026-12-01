using Content.Shared.AlertLevel;
using Content.Shared.Mindshield;
using Content.Shared.Station;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.FiringPins;

public sealed partial class GammaFiringPinSystem : EntitySystem
{
    [Dependency] private SharedStationSystem _station = default!;
    [Dependency] private AlertLevelSystem _alerts = default!;
    [Dependency] private MindShieldSystem _mindShield = default!;

    private static readonly HashSet<ProtoId<AlertLevelPrototype>> AllowedLevels = ["Gamma", "DeltaNuke", "Epsilon"];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GammaFiringPinComponent, FiringPinFireAttemptEvent>(OnFireAttempt);
    }

    private void OnFireAttempt(Entity<GammaFiringPinComponent> ent, ref FiringPinFireAttemptEvent args)
    {
        _mindShield.GetMindshieldStatus(args.User, out var protectedMind, out var visibleMindShield);
        var station = _station.GetOwningStation(args.Gun);
        if (!(protectedMind || visibleMindShield) || station == null || !_alerts.TryGetLevel(station.Value, out var level) || level is not { } current || !AllowedLevels.Contains(current))
            args.Cancelled = true;
    }
}
