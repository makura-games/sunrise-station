#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.TileAttacks;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.TileAttacks;

/// <summary>
/// Общее для тестов атак по тайлам и боссов: мобы, которых можно ранить и сбить с ног. Урон не разбрасывается случайно.
/// </summary>
public abstract class ArenaFixture : GroundFixture
{
    protected const string Mob = "SunriseArenaTestMob";

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    [TestPrototypes]
    private const string ArenaPrototypes = @"
- type: entity
  id: SunriseArenaTestMob
  parent: [ BaseMob, MobDamageable ]
  components:
  - type: StandingState
  - type: Crawler
";

    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;

    [SetUp]
    public async Task PrepareArena()
    {
        await OverrideCVar(Side.Server, SunriseCCVars.DamageNegativeVariance, 0f);

        // Невесомого моба нельзя сбить с ног.
        await Server.WaitPost(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(Ground);
            gravity.Enabled = true;
            gravity.Inherent = true;
        });
    }

    protected EntityUid SpawnMob(int x, int y)
    {
        return SSpawnAtPosition(Mob, At(x, y));
    }

    protected EntityUid SpawnPlayer(ICommonSession session, EntityCoordinates coordinates)
    {
        var uid = SSpawnAtPosition(Mob, coordinates);
        Assert.That(Server.PlayerMan.SetAttachedEntity(session, uid), Is.True);
        return uid;
    }

    /// <summary>
    /// Расстояние в тайлах между двумя сущностями.
    /// </summary>
    protected float GetDistance(EntityUid first, EntityUid second)
    {
        return (_transform.GetWorldPosition(first) - _transform.GetWorldPosition(second)).Length();
    }

    protected float GetDamage(EntityUid uid)
    {
        return _damageable.GetTotalDamage(uid).Float();
    }

    protected void Hurt(EntityUid uid, float amount, EntityUid? origin = null)
    {
        _damageable.ChangeDamage(uid, new DamageSpecifier(SProtoMan.Index(Blunt), amount), origin: origin);
    }

    /// <summary>
    /// Гоняет игру по одному тику и записывает все начавшиеся за это время атаки.
    /// </summary>
    protected async Task<List<RecordedAttack>> RecordAttacks(float seconds)
    {
        var known = new HashSet<EntityUid>();
        var recorded = new List<RecordedAttack>();

        await Server.WaitPost(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<ActiveTileAttackComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                known.Add(uid);
            }
        });

        for (var i = Pair.SecondsToTicks(seconds); i > 0; i--)
        {
            await Server.WaitRunTicks(1);
            await Server.WaitPost(() =>
            {
                var query = SEntMan.EntityQueryEnumerator<ActiveTileAttackComponent>();
                while (query.MoveNext(out var uid, out var attack))
                {
                    if (known.Add(uid))
                        recorded.Add(new RecordedAttack(attack.Attack, attack.StartTime, attack.Centre));
                }
            });
        }

        return recorded;
    }

    protected readonly record struct RecordedAttack(string Attack, TimeSpan Time, Vector2i Centre);
}
