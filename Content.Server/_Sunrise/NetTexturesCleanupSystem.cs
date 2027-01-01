using Content.Shared.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server._Sunrise;

/// <summary>
/// Очищает привязанные к раунду динамические ресурсы NetTexturesManager при рестарте раунда.
/// </summary>
public sealed partial class NetTexturesCleanupSystem : EntitySystem
{
    [Dependency] private NetTexturesManager _netTexturesManager = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _netTexturesManager.ClearRoundCaches();
    }
}
