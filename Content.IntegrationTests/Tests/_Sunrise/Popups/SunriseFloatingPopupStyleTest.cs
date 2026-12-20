#nullable enable
using System;
using System.Collections.Generic;
using Content.Shared._Sunrise.Popups;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Popups;

[TestFixture]
[NonParallelizable]
public sealed class SunriseFloatingPopupStyleTest
{
    [Test]
    public async Task StyleIndexRefreshesAfterReload()
    {
        // Изменённые прототипы не должны попасть в другую пару из пула.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Destructive = true });
        await pair.Server.WaitPost(() =>
        {
            var changed = new Dictionary<Type, HashSet<string>>();
            pair.Server.ProtoMan.LoadString("""
                - type: sunriseFloatingPopupStyle
                  id: SunriseFloatingPopupDamageBlunt
                  damageType: Slash
                  accentColor: "#EAA15B"
                - type: sunriseFloatingPopupStyle
                  id: SunriseFloatingPopupDamageSlash
                  accentColor: "#EF6B73"
                """, overwrite: true, changed: changed);
            pair.Server.ProtoMan.ReloadPrototypes(changed);
        });
        await pair.Server.WaitAssertion(() =>
        {
            var styles = pair.Server.System<SunriseFloatingPopupStyleSystem>();
            Assert.That(styles.GetDamageStyle("Slash").ID, Is.EqualTo("SunriseFloatingPopupDamageBlunt"));
            Assert.That(styles.GetDamageStyle("Blunt").ID, Is.EqualTo(SunriseFloatingPopupStyleSystem.FallbackStyle.Id));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DuplicateDamageStylesDoNotPartiallyReplaceIndex()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        Exception? error = null;
        var styles = pair.Server.System<SunriseFloatingPopupStyleSystem>();
        ProtoId<SunriseFloatingPopupStylePrototype> slashStyle = "SunriseFloatingPopupDamageSlash";
        var slash = pair.Server.ProtoMan.Index(slashStyle);
        try
        {
            await pair.Server.WaitPost(() =>
            {
                slash.DamageType = "Blunt";
                try
                {
                    RaiseStyleReload(pair.Server.EntMan);
                }
                catch (InvalidOperationException exception)
                {
                    error = exception;
                }
            });
            await pair.Server.WaitAssertion(() =>
            {
                Assert.That(error, Is.Not.Null, "Дубли типа урона должны отвергаться.");
                Assert.That(styles.GetDamageStyle("Blunt").ID, Is.EqualTo("SunriseFloatingPopupDamageBlunt"));
                Assert.That(styles.GetDamageStyle("Slash").ID, Is.EqualTo("SunriseFloatingPopupDamageSlash"));
            });
        }
        finally
        {
            await pair.Server.WaitPost(() =>
            {
                slash.DamageType = "Slash";
                RaiseStyleReload(pair.Server.EntMan);
            });
        }

        await pair.CleanReturnAsync();
    }

    private static void RaiseStyleReload(IEntityManager entities)
    {
        var changed = new PrototypesReloadedEventArgs(
            [typeof(SunriseFloatingPopupStylePrototype)],
            new Dictionary<Type, PrototypesReloadedEventArgs.PrototypeChangeSet>());
        entities.EventBus.RaiseEvent(EventSource.Local, changed);
    }
}
