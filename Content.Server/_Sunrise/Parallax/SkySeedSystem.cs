using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Parallax;
using Robust.Shared.Configuration;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Parallax;

/// <summary>
/// Выдаёт картам с параллаксом случайный seed неба на раунд, чтобы раскладка звёзд,
/// туманностей и оттенки объектов менялись от раунда к раунду.
/// </summary>
public sealed partial class SkySeedSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;

    // Шейдеры неба работают в домене хеша 4096, больший seed ничего не добавляет.
    private const int MaxSeed = 4096;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ParallaxComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<ParallaxComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Seed != 0 || !_cfg.GetCVar(SunriseCCVars.ParallaxRoundSeed))
            return;

        ent.Comp.Seed = _random.Next(1, MaxSeed);
        Dirty(ent);
    }
}
