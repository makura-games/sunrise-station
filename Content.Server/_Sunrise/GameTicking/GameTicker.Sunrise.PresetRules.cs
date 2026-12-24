using Content.Server._Sunrise.GameTicking.Events;

// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking;

public sealed partial class GameTicker
{
    /// <summary>
    /// Сбрасывает режим на заданный в настройках сервера.
    /// </summary>
    public void ResetGamePreset()
    {
        InitializeGamePreset();
    }

    private void RaiseBeforeGamePresetRulesAdded()
    {
        var ev = new BeforeGamePresetRulesAddedEvent();
        RaiseLocalEvent(ref ev);
    }
}
