using Content.Shared._Sunrise.Options;
using Robust.Client.Input;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Options;

/// <summary>
/// Отвечает на серверный опрос только нормализованными значениями настроек меню.
/// </summary>
public sealed partial class SettingsMetricsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IInputManager _input = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SettingsMetricsRequestEvent>(OnRequest);
    }

    private void OnRequest(SettingsMetricsRequestEvent args)
    {
        var settings = SettingsMetricsCatalog.Settings;
        var values = new ushort[settings.Length];
        for (var i = 0; i < settings.Length; i++)
        {
            var setting = settings[i];
            if (setting.CVar is { } cvar && _cfg.IsCVarRegistered(cvar.Name))
                values[i] = setting.Encode(_cfg.GetCVar(cvar.Name));
            else if (setting.KeyFunction is { } function)
            {
                var bindings = _input.GetKeyBindings(function);
                var binding = bindings.Count > 0 ? bindings[0] : null;
                values[i] = SettingsKeyBindingEncoding.Encode(binding?.BaseKey.ToString(),
                    binding?.Mod1.ToString(), binding?.Mod2.ToString(), binding?.Mod3.ToString());
            }
        }

        RaiseNetworkEvent(new SettingsMetricsResponseEvent(args.RequestId, SettingsMetricsCatalog.Version, values));
    }
}
