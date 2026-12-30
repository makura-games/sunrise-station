using System.Linq;
using Content.Shared._Sunrise.Options;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.Input;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Options;

/// <summary>
/// Отправляет серверу отличия настроек меню от значений по умолчанию: после входа и после изменения.
/// До закрытия уведомления о сборе ничего не отправляется.
/// </summary>
public sealed partial class SettingsMetricsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    // Объединяет серию изменений, например движение ползунка, в один отчёт.
    private static readonly TimeSpan SendDelay = TimeSpan.FromSeconds(10);

    private static readonly HashSet<string> CollectedCVars = SettingsMetricsCatalog.Settings
        .Where(setting => setting.CVar != null)
        .Select(setting => setting.Name)
        .ToHashSet();

    private Dictionary<string, string>? _lastSent;
    private TimeSpan? _sendAt;
    private bool _canSend;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, SunriseCCVars.SettingsTelemetryEnabled, _ => UpdateCanSend());
        Subs.CVar(_cfg, SunriseCCVars.SettingsTelemetryNoticeSeen, _ => UpdateCanSend());
        UpdateCanSend();

        _cfg.OnCVarValueChanged += OnCVarChanged;
        _input.OnKeyBindingAdded += OnKeyBindingChanged;
        _input.OnKeyBindingRemoved += OnKeyBindingChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _cfg.OnCVarValueChanged -= OnCVarChanged;
        _input.OnKeyBindingAdded -= OnKeyBindingChanged;
        _input.OnKeyBindingRemoved -= OnKeyBindingChanged;
    }

    private void UpdateCanSend()
    {
        _canSend = _cfg.GetCVar(SunriseCCVars.SettingsTelemetryEnabled) &&
                   _cfg.GetCVar(SunriseCCVars.SettingsTelemetryNoticeSeen);

        // После повторного включения сервер уже не помнит прежний отчёт.
        _lastSent = null;
        ScheduleSend();
    }

    private void OnCVarChanged(CVarChangeInfo info)
    {
        if (CollectedCVars.Contains(info.Name))
            ScheduleSend();
    }

    private void OnKeyBindingChanged(IKeyBinding binding)
    {
        ScheduleSend();
    }

    private void ScheduleSend()
    {
        _sendAt = _canSend ? _timing.RealTime + SendDelay : null;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_sendAt is not { } sendAt || _timing.RealTime < sendAt)
            return;

        _sendAt = null;
        var values = CollectChanged();
        if (_lastSent != null && _lastSent.Count == values.Count && !_lastSent.Except(values).Any())
            return;

        _lastSent = values;
        RaiseNetworkEvent(new SettingsMetricsReportEvent(values));
    }

    private Dictionary<string, string> CollectChanged()
    {
        var values = new Dictionary<string, string>();
        foreach (var setting in SettingsMetricsCatalog.Settings)
        {
            var label = GetLabel(setting);
            if (label != setting.DefaultLabel)
                values.Add(setting.Name, label);
        }

        return values;
    }

    private string GetLabel(SettingsMetricDefinition setting)
    {
        if (setting.CVar is { } cvar)
            return setting.GetLabel(_cfg.GetCVar<object>(cvar.Name), _prototype);

        if (setting.KeyFunction is not { } function || !_input.IsKeyFunctionModified(function))
            return setting.DefaultLabel;

        // Меню показывает первую привязку как основную.
        var binding = _input.GetKeyBindings(function).FirstOrDefault();
        return SettingsKeyBindingEncoding.GetLabel(
            binding?.BaseKey.ToString(),
            binding?.Mod1.ToString(),
            binding?.Mod2.ToString(),
            binding?.Mod3.ToString());
    }
}
