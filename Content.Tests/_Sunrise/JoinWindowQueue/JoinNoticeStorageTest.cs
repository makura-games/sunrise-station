#nullable enable

using System.Collections.Generic;
using Content.Client._Sunrise.JoinNotices;
using Content.Shared._Sunrise.JoinNotices;
using NUnit.Framework;

namespace Content.Tests._Sunrise.JoinWindowQueue;

[TestFixture]
[TestOf(typeof(JoinNoticeStorage))]
public sealed class JoinNoticeStorageTest
{
    [Test]
    public void ParseIdsTrimsDeduplicatesAndSkipsEmpty()
    {
        var ids = JoinNoticeStorage.ParseIds(" NoticeA , NoticeB;NoticeA, , NoticeC ; ");
        Assert.That(ids, Is.EqualTo(new[] { "NoticeA", "NoticeB", "NoticeC" }));
    }

    [Test]
    public void SeenMapRoundTripsAndIgnoresMalformedEntries()
    {
        var parsed = JoinNoticeStorage.ParseSeenMap("first:AAA111, broken, :empty, second:BBB222, third:");
        Assert.That(parsed, Has.Count.EqualTo(2));
        Assert.That(parsed["first"], Is.EqualTo("AAA111"));
        Assert.That(parsed["second"], Is.EqualTo("BBB222"));

        var serialized = JoinNoticeStorage.SerializeSeenMap(parsed);
        var reparsed = JoinNoticeStorage.ParseSeenMap(serialized);
        Assert.That(reparsed, Is.EqualTo(parsed));
    }

    [Test]
    public void JoinNoticeHashChangesWhenContentChanges()
    {
#pragma warning disable RA0039 // Юнит-тест хеширования прототипа без загрузки PrototypeManager
        var a = new JoinNoticePrototype
        {
            Title = "Title",
            Subtitle = "Sub",
            Message = "Hello",
            ActionText = "Open",
            ActionUrl = "https://example.com",
        };
        var b = new JoinNoticePrototype
        {
            Title = "Title",
            Subtitle = "Sub",
            Message = "Hello updated",
            ActionText = "Open",
            ActionUrl = "https://example.com",
        };
#pragma warning restore RA0039

        Assert.That(JoinNoticeStorage.ComputeHash(a), Is.Not.EqualTo(JoinNoticeStorage.ComputeHash(b)));
    }

    [Test]
    public void ExperimentalBuildHashChangesWhenFeatureChanges()
    {
#pragma warning disable RA0039 // Юнит-тест хеширования прототипа без загрузки PrototypeManager
        var notice = new ExperimentalBuildNoticePrototype
        {
            Title = "Exp",
            Description = "Desc",
        };
        var featuresA = new[]
        {
            new ExperimentalBuildFeaturePrototype { Name = "Feat 1", Description = "Desc 1", Tag = "New" },
        };
        var featuresB = new[]
        {
            new ExperimentalBuildFeaturePrototype { Name = "Feat 1", Description = "Desc 1 changed", Tag = "New" },
        };
#pragma warning restore RA0039

        Assert.That(
            JoinNoticeStorage.ComputeHash(notice, featuresA),
            Is.Not.EqualTo(JoinNoticeStorage.ComputeHash(notice, featuresB)));
    }
}
