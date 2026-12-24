using Content.Server.Voting.Managers;
using NUnit.Framework;

// ReSharper disable once CheckNamespace
namespace Content.Tests._Sunrise.Voting;

[TestFixture]
public sealed class PresetVoteCycleTest
{
    /// <summary>
    /// Проверяет дублирование.
    /// </summary>
    [Test]
    public void MarkSelected_TracksPresetAndDoesNotDuplicateIt()
    {
        var cycle = new PresetVoteCycle();

        cycle.MarkSelected("ModeA");
        cycle.MarkSelected("ModeA");

        Assert.That(cycle.SelectedPresetIds, Does.Contain("ModeA"));
        Assert.That(cycle.SelectedPresetIds, Has.Count.EqualTo(1));
        Assert.That(cycle.IsSelected("ModeA"), Is.True);
    }

    /// <summary>
    /// Проверяет не паоадает ли уже выбранный режим в следующий пул
    /// </summary>
    [Test]
    public void IsSelected_KeepsPreviouslySelectedModesUnavailableUntilReset()
    {
        var cycle = new PresetVoteCycle();
        cycle.MarkSelected("ModeA");
        cycle.MarkSelected("ModeB");

        Assert.That(cycle.IsSelected("ModeA"), Is.True);
        Assert.That(cycle.IsSelected("ModeB"), Is.True);
        Assert.That(cycle.IsSelected("ModeC"), Is.False);
    }

    /// <summary>
    /// Проверяет возвращает ли Н-ное значение при пустой категории
    /// </summary>
    [Test]
    public void GetAvailablePresetIds_ReturnsNoModesForAnExhaustedCategory()
    {
        var cycle = new PresetVoteCycle();
        cycle.MarkSelected("ModeA");
        cycle.MarkSelected("ModeB");

        var availablePresetIds = cycle.GetAvailablePresetIds(["ModeA", "ModeB"]);

        Assert.That(availablePresetIds, Is.Empty);
    }

    /// <summary>
    /// Что то проверяет
    /// </summary>
    [Test]
    public void GetAvailablePresetIds_FiltersSelectedModesFromMixedCategory()
    {
        var cycle = new PresetVoteCycle();
        cycle.MarkSelected("ModeA");

        var availablePresetIds = cycle.GetAvailablePresetIds(["ModeA", "ModeB"]);

        Assert.That(availablePresetIds, Is.EqualTo(new[] { "ModeB" }));
    }

    /// <summary>
    /// Проверяет сброс цикла голосования
    /// </summary>
    [Test]
    public void Reset_ClearsHistoryAndAllowsModesAgain()
    {
        var cycle = new PresetVoteCycle();
        cycle.MarkSelected("ModeA");
        cycle.MarkSelected("ModeB");

        cycle.Reset();

        Assert.That(cycle.SelectedPresetIds, Is.Empty);
        Assert.That(cycle.IsSelected("ModeA"), Is.False);
        Assert.That(cycle.IsSelected("ModeB"), Is.False);
    }
}
