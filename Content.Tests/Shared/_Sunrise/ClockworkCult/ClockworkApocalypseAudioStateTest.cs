using System;
using Content.Shared._Sunrise.ClockworkCult;
using NUnit.Framework;
using Robust.Shared.Audio.Systems;

namespace Content.Tests.Shared._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkApocalypseAudioStateTest
{
    private static readonly ClockworkApocalypseAudioState State = new(
        TimeSpan.FromSeconds(75),
        TimeSpan.FromSeconds(88.5),
        TimeSpan.FromSeconds(89),
        TimeSpan.FromSeconds(91),
        TimeSpan.FromSeconds(95));

    [Test]
    public void SchedulePreservesConfiguredTimingAndServerStartTime()
    {
        var start = TimeSpan.FromSeconds(100);
        var state = ClockworkApocalypseAudioState.Create(start, 90f, 15f, 1.5f, 1f, 1f, 4f);
        Assert.That(state, Is.EqualTo(new ClockworkApocalypseAudioState(
            start + State.FadeStart,
            start + State.FadeEnd,
            start + State.SilenceStart,
            start + State.RestoreStart,
            start + State.End)));
        Assert.That(ClockworkApocalypseAudioState.Create(start, 0.7f, 15f, 1.5f, 1f).GetGain(start), Is.EqualTo(1f));
    }

    [TestCase(74, 1f)]
    [TestCase(75, 1f)]
    [TestCase(89, 0f)]
    [TestCase(89.5, 0f)]
    [TestCase(90, 0f)]
    [TestCase(90.9, 0f)]
    [TestCase(91, 0f)]
    [TestCase(95, 1f)]
    [TestCase(96, 1f)]
    public void SilenceShiftsRestoreByOneSecondAndCannotRemainAfterEnd(double seconds, float gain)
    {
        Assert.That(State.GetGain(TimeSpan.FromSeconds(seconds)), Is.EqualTo(gain));
    }

    [Test]
    public void FadeUsesTheExistingDecibelCurve()
    {
        Assert.Multiple(() =>
        {
            Assert.That(State.GetGain(TimeSpan.FromSeconds(81.75)),
                Is.EqualTo(SharedAudioSystem.VolumeToGain(-20.5f)).Within(0.000001f));
            Assert.That(State.GetGain(TimeSpan.FromSeconds(88.5)),
                Is.EqualTo(SharedAudioSystem.VolumeToGain(-41f)).Within(0.000001f));
        });
    }

    [Test]
    public void RestoreWaitsForConfiguredWaveOffset()
    {
        var state = ClockworkApocalypseAudioState.Create(TimeSpan.Zero, 90f, 15f, 1.5f, 1f,
            climaxWaveOffset: 3f);
        Assert.That(state.RestoreStart, Is.EqualTo(TimeSpan.FromSeconds(94)));
        Assert.That(state.GetGain(TimeSpan.FromSeconds(93)), Is.Zero);
    }

    [Test]
    public void RestoreUsesSmoothEaseInCurve()
    {
        Assert.Multiple(() =>
        {
            Assert.That(State.GetGain(TimeSpan.FromSeconds(92)),
                Is.EqualTo(0.0244140625f).Within(0.000001f));
            Assert.That(State.GetGain(TimeSpan.FromSeconds(93)),
                Is.EqualTo(0.25f).Within(0.000001f));
            Assert.That(State.GetGain(TimeSpan.FromSeconds(94)),
                Is.EqualTo(0.7119140625f).Within(0.000001f));
        });
    }
}
