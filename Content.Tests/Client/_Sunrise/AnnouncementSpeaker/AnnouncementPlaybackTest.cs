using System;
using Content.Client._Sunrise.AnnouncementSpeaker;
using NUnit.Framework;

namespace Content.Tests.Client._Sunrise.AnnouncementSpeaker;

[TestFixture]
public sealed class AnnouncementPlaybackTest
{
    [Test]
    public void SignalFinishesBeforeSpeechStarts()
    {
        var signal = TimeSpan.FromSeconds(1.66);
        var speech = TimeSpan.FromSeconds(10);
        Assert.Multiple(() =>
        {
            Assert.That(AnnouncementPlayback.GetPhase(TimeSpan.FromSeconds(1), signal, speech), Is.EqualTo(AnnouncementPhase.Signal));
            Assert.That(AnnouncementPlayback.GetPhase(signal, signal, speech), Is.EqualTo(AnnouncementPhase.Pause));
            Assert.That(AnnouncementPlayback.GetPhase(signal + AnnouncementPlayback.SignalPause, signal, speech), Is.EqualTo(AnnouncementPhase.Speech));
            Assert.That(AnnouncementPlayback.GetPhase(signal + AnnouncementPlayback.SignalPause + speech, signal, speech), Is.EqualTo(AnnouncementPhase.Finished));
        });
    }

    [Test]
    public void MissingSignalDoesNotDelaySpeech()
    {
        Assert.That(AnnouncementPlayback.GetPhase(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(2)), Is.EqualTo(AnnouncementPhase.Speech));
        Assert.That(AnnouncementPlayback.GetPhase(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero), Is.EqualTo(AnnouncementPhase.Finished));
    }

    [Test]
    public void UnobstructedSpeakerCanBeatCloserOccludedSpeaker()
    {
        var behindWall = AnnouncementPlayback.GetAudibility(2f, 1f, 8f);
        var inRoom = AnnouncementPlayback.GetAudibility(4f, 1f, 0f);
        Assert.That(inRoom, Is.GreaterThan(behindWall));
        Assert.That(AnnouncementPlayback.GetAudibility(1f, 0f, 0f), Is.Zero);
    }

    [Test]
    public void SimilarSpeakersDoNotCauseRepeatedSwitches()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AnnouncementPlayback.ShouldSwitch(1f, 1.1f), Is.False);
            Assert.That(AnnouncementPlayback.ShouldSwitch(1f, 1.3f), Is.True);
            Assert.That(AnnouncementPlayback.ShouldSwitch(0f, 0.1f), Is.True);
            Assert.That(AnnouncementPlayback.ShouldSwitch(0f, 0f), Is.False);
        });
    }

    [Test]
    public void HandoverKeepsCombinedWeightAtOne()
    {
        var incoming = 0f;
        var outgoing = 1f;
        for (var i = 0; i < 10; i++)
        {
            incoming = AnnouncementPlayback.Fade(incoming, true, 0.02f);
            outgoing = AnnouncementPlayback.Fade(outgoing, false, 0.02f);
            Assert.That(outgoing + incoming, Is.EqualTo(1f).Within(0.0001f));
        }

        Assert.That(incoming, Is.EqualTo(1f).Within(0.0001f));
        Assert.That(AnnouncementPlayback.Fade(1f, false, 1f), Is.Zero);
    }

    [Test]
    public void LongSignalFinishesBeforeSpeechStarts()
    {
        var signal = TimeSpan.FromSeconds(38);
        var speech = TimeSpan.FromSeconds(6);
        Assert.Multiple(() =>
        {
            Assert.That(AnnouncementPlayback.GetPhase(TimeSpan.FromSeconds(4.9), signal, speech), Is.EqualTo(AnnouncementPhase.Signal));
            Assert.That(AnnouncementPlayback.GetPhase(TimeSpan.FromSeconds(5.0), signal, speech), Is.EqualTo(AnnouncementPhase.Signal));
            Assert.That(AnnouncementPlayback.GetPhase(signal, signal, speech), Is.EqualTo(AnnouncementPhase.Pause));
            Assert.That(AnnouncementPlayback.GetPhase(signal + AnnouncementPlayback.SignalPause, signal, speech), Is.EqualTo(AnnouncementPhase.Speech));
            Assert.That(AnnouncementPlayback.GetPhase(signal + AnnouncementPlayback.SignalPause + speech, signal, speech), Is.EqualTo(AnnouncementPhase.Finished));
            Assert.That(AnnouncementPlayback.IsSignalActive(TimeSpan.FromSeconds(37.9), signal), Is.True);
            Assert.That(AnnouncementPlayback.IsSignalActive(TimeSpan.FromSeconds(38.0), signal), Is.False);
        });
    }

    [Test]
    public void SignalOnlySkipsPauseBeforeFinished()
    {
        var shortSignal = TimeSpan.FromSeconds(1.66);
        var longSignal = TimeSpan.FromSeconds(38);
        Assert.Multiple(() =>
        {
            Assert.That(AnnouncementPlayback.GetPhase(TimeSpan.FromSeconds(1.65), shortSignal, TimeSpan.Zero), Is.EqualTo(AnnouncementPhase.Signal));
            Assert.That(AnnouncementPlayback.GetPhase(shortSignal, shortSignal, TimeSpan.Zero), Is.EqualTo(AnnouncementPhase.Finished));
            Assert.That(AnnouncementPlayback.GetPhase(longSignal, longSignal, TimeSpan.Zero), Is.EqualTo(AnnouncementPhase.Finished));
            Assert.That(AnnouncementPlayback.GetPhase(TimeSpan.FromSeconds(5.0), longSignal, TimeSpan.Zero), Is.EqualTo(AnnouncementPhase.Signal));
        });
    }

    [Test]
    public void LinearAttenuationClampsAtReferenceAndMaxDistance()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AnnouncementPlayback.GetAttenuation(0.5f, 1f, 1f, 25f), Is.EqualTo(1f));
            Assert.That(AnnouncementPlayback.GetAttenuation(1f, 1f, 1f, 25f), Is.EqualTo(1f));
            Assert.That(AnnouncementPlayback.GetAttenuation(13f, 1f, 1f, 25f), Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(AnnouncementPlayback.GetAttenuation(25f, 1f, 1f, 25f), Is.Zero);
            Assert.That(AnnouncementPlayback.GetAttenuation(30f, 1f, 1f, 25f), Is.Zero);
        });
    }
}
