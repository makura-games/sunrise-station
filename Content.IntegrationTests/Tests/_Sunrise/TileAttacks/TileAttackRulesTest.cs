#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.TileAttacks;
using Content.Shared._Sunrise.TileAttacks;
using Content.Shared.Movement.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Sunrise.TileAttacks;

/// <summary>
/// Правила, по которым игрок читает любую атаку по тайлам: удар виден заранее, и от него можно уйти.
/// Проверяются все атаки игры, у которых есть урон.
/// </summary>
public sealed class TileAttackRulesTest : ArenaFixture
{
    // Столько игроку нужно, чтобы заметить предупреждение и решить, куда бежать
    private static readonly TimeSpan Reaction = TimeSpan.FromSeconds(0.4);

    // За столько бегущий проходит один тайл
    private static readonly TimeSpan Stride =
        TimeSpan.FromSeconds(1f / MovementSpeedModifierComponent.DefaultBaseSprintSpeed);

    private static readonly Vector2i[] Directions = [Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right];

    [SidedDependency(Side.Server)] private readonly TileAttackSystem _tileAttack = default!;

    [Test]
    [RunOnSide(Side.Server)]
    public void EveryAttackCanBeLeftOnFoot()
    {
        var caster = SpawnMob(0, 0);
        var victim = SpawnMob(0, 0);

        using (Assert.EnterMultipleScope())
        {
            foreach (var attack in GetAttacks())
            {
                // Центр атаки бывает и под жертвой, и под атакующим в стороне от неё
                for (var distance = 0; distance <= 4; distance++)
                {
                    _tileAttack.TryStart(caster, At(-distance, 0), victim, attack, rage: 1f, extraTargets: 5);
                    var active = SEntMan.AllEntities<ActiveTileAttackComponent>().Single();
                    Assert.That(CanLeave(active.Comp.Steps, attack), Is.True, $"{attack.ID}, {distance} tiles away");
                    SDeleteNow(active);
                }
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void WarningStaysUntilTheHit()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var attack in GetAttacks())
            {
                // Если на тайлах знаков нет, предупреждает метка в центре, а она видна с самого начала атаки
                var (warning, hit) = attack.TileEffect != null
                    ? (attack.TileEffect, attack.Windup)
                    : (attack.CentreEffect, attack.Delay + attack.Windup);

                Assert.That(GetLifetime(warning), Is.GreaterThan(hit.TotalSeconds - 0.01), attack.ID);
            }
        }
    }

    // Вспышка нарисована внутри анимации этих знаков, через столько секунд после их появления
    [TestCase("SunriseEffectRuneBlast", 0.9)]
    [TestCase("SunriseEffectRuneTeleport", 1.2)]
    [RunOnSide(Side.Server)]
    public void HitComesWithTheFlash(string effect, double flash)
    {
        var hits = new Dictionary<string, double>();
        foreach (var attack in GetAttacks())
        {
            if (attack.CentreEffect?.Id == effect)
                hits.Add(attack.ID, (attack.Delay + attack.Windup).TotalSeconds);
            else if (attack.TileEffect?.Id == effect)
                hits.Add(attack.ID, attack.Windup.TotalSeconds);
        }

        Assert.That(hits, Is.Not.Empty);
        using (Assert.EnterMultipleScope())
        {
            foreach (var (attack, hit) in hits)
            {
                Assert.That(hit, Is.EqualTo(flash).Within(0.05), attack);
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void ChasersAreSlowerThanARunningPlayer()
    {
        // Те, что не идут, а появляются под целью, отстают от неё сами: их удар приходит с задержкой
        var walking = Pair.GetPrototypesWithComponent<TileAttackChaserComponent>()
            .Where(x => x.Item2.TargetSpread == null)
            .ToList();

        Assert.That(walking, Is.Not.Empty);
        using (Assert.EnterMultipleScope())
        {
            foreach (var (prototype, chaser) in walking)
            {
                Assert.That(chaser.StepDelay + chaser.StepDelayPerRage, Is.GreaterThan(Stride), prototype.ID);
            }
        }
    }

    private List<TileAttackPrototype> GetAttacks()
    {
        var attacks = SProtoMan.EnumeratePrototypes<TileAttackPrototype>()
            .Where(x => !x.Damage.Empty && !Pair.IsTestPrototype(x))
            .ToList();

        Assert.That(attacks, Is.Not.Empty);
        return attacks;
    }

    /// <summary>
    /// Сколько секунд виден эффект. Если его нет, ноль.
    /// </summary>
    private double GetLifetime(EntProtoId? effect)
    {
        return effect is { } id &&
               SProtoMan.Index(id).TryComp<TimedDespawnComponent>(out var despawn, SEntMan.ComponentFactory)
            ? despawn.Lifetime
            : 0d;
    }

    /// <summary>
    /// Уйдёт ли от всех ударов тот, кто стоит на нулевом тайле и, заметив атаку, бежит в лучшую сторону.
    /// </summary>
    private static bool CanLeave(List<TileAttackStep> steps, TileAttackPrototype attack)
    {
        var safe = new HashSet<Vector2i> { Vector2i.Zero };
        var end = steps[^1].Offset + attack.Windup + attack.ImpactWindow;

        for (var time = TimeSpan.Zero; time < end; time += Stride)
        {
            var hit = steps
                .Where(x => x.Offset + attack.Windup < time + Stride)
                .Where(x => x.Offset + attack.Windup + attack.ImpactWindow > time)
                .SelectMany(x => x.Tiles)
                .ToHashSet();

            safe.ExceptWith(hit);

            if (time < Reaction)
                continue;

            foreach (var tile in safe.ToArray())
            {
                safe.UnionWith(Directions.Select(direction => tile + direction));
            }

            // Ступить туда, где ещё бьёт, тоже нельзя
            safe.ExceptWith(hit);
        }

        return safe.Count > 0;
    }
}
