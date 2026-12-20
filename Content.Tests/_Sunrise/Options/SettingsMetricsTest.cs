using System;
using System.Linq;
using Content.Client.Administration;
using Content.Client.Administration.UI.Tabs.PlayerTab;
using Content.Shared.CCVar;
using Content.Shared._Sunrise.Options;
using NUnit.Framework;
using Robust.Shared.Configuration;

namespace Content.Tests._Sunrise.Options;

[TestFixture]
public sealed class SettingsMetricsTest
{
    [Test]
    public void CatalogHasUniqueSettingsAndBoundedValues()
    {
        var settings = SettingsMetricsCatalog.Settings;
        Assert.That(settings.Length, Is.InRange(1, 512));
        Assert.That(settings.Select(setting => setting.Name).Distinct().Count(), Is.EqualTo(settings.Length));
        foreach (var setting in settings)
        {
            Assert.That(setting.Name.Length, Is.InRange(1, 160));
            Assert.That(setting.Labels.Select(label => label.Length), Is.All.InRange(1, 128));
            Assert.That(setting.Labels.Length, Is.InRange(2, setting.KeyFunction == null ? 255 : ushort.MaxValue), setting.Name);
            Assert.That(setting.Labels.Distinct().Count(), Is.EqualTo(setting.Labels.Length), setting.Name);
            if (setting.CVar != null)
                Assert.That(setting.Encode(setting.CVar.DefaultValue), Is.GreaterThan(0), setting.Name);
        }
    }

    [Test]
    public void SnapshotRejectsMalformedValues()
    {
        var values = new ushort[SettingsMetricsCatalog.Settings.Length];
        Assert.That(SettingsMetricsCatalog.IsValid(values), Is.True);
        Assert.That(SettingsMetricsCatalog.IsValid(null), Is.False);
        Assert.That(SettingsMetricsCatalog.IsValid(new ushort[values.Length - 1]), Is.False);
        Assert.That(SettingsMetricsCatalog.IsValid(new ushort[values.Length + 1]), Is.False);
        values[0] = ushort.MaxValue;
        Assert.That(SettingsMetricsCatalog.IsValid(values), Is.False);
    }

    [Test]
    public void KeyCombinationsAreCanonicalBoundedAndDoNotContainArbitraryText()
    {
        var plain = SettingsKeyBindingEncoding.Encode("W");
        Assert.That(plain, Is.GreaterThan(byte.MaxValue));
        Assert.That(SettingsKeyBindingEncoding.Labels[plain], Is.EqualTo("W"));
        var chord = SettingsKeyBindingEncoding.Encode("K", "Shift", "Control", "Alt");
        Assert.That(SettingsKeyBindingEncoding.Labels[chord], Is.EqualTo("Ctrl+Alt+Shift+K"));
        Assert.That(chord, Is.EqualTo(SettingsKeyBindingEncoding.Encode("K", "Alt", "Shift", "Control")));
        Assert.That(SettingsKeyBindingEncoding.Encode("K", "LSystem"),
            Is.EqualTo(SettingsKeyBindingEncoding.Encode("K", "RSystem")));
        Assert.That(SettingsKeyBindingEncoding.Labels[SettingsKeyBindingEncoding.Encode(null)], Is.EqualTo("unbound"));
        Assert.That(SettingsKeyBindingEncoding.Labels[SettingsKeyBindingEncoding.Encode("private macro text")], Is.EqualTo("other"));
        Assert.That(SettingsKeyBindingEncoding.Labels[SettingsKeyBindingEncoding.Encode("K", "Q")], Is.EqualTo("other"));
        Assert.That(SettingsKeyBindingEncoding.IsKnownLabel("Ctrl+private macro text"), Is.False);

        var values = new ushort[SettingsMetricsCatalog.Settings.Length];
        var index = System.Array.FindIndex(SettingsMetricsCatalog.Settings, setting => setting.KeyFunction != null);
        values[index] = chord;
        Assert.That(SettingsMetricsCatalog.IsValid(values), Is.True);
        values[index] = (ushort) SettingsKeyBindingEncoding.Labels.Length;
        Assert.That(SettingsMetricsCatalog.IsValid(values), Is.False);
    }

    [Test]
    public void ArbitraryStringsAreGroupedWithoutSendingTheirContents()
    {
        var definition = new SettingsMetricDefinition(CVarDef.Create("test.device", ""));
        var encoded = definition.Encode("Player private device name");
        Assert.That(definition.Labels[encoded], Is.EqualTo("custom"));
        Assert.That(definition.Labels[definition.Encode("")], Is.EqualTo("default"));
    }

    [Test]
    public void NumbersAreBoundedAndFloatBoundariesAreStable()
    {
        var definition = new SettingsMetricDefinition(CVarDef.Create("test.volume", 0.1f));
        Assert.That(definition.Labels[definition.Encode(0.1f)], Is.EqualTo("up_to_0.1"));
        Assert.That(definition.Labels[definition.Encode(0.1001f)], Is.EqualTo("up_to_0.2"));
        Assert.That(definition.Labels[definition.Encode(double.MaxValue)], Is.EqualTo("above_8192"));
        Assert.That(definition.Encode(float.NaN), Is.Zero);
        Assert.That(definition.Encode(float.PositiveInfinity), Is.Zero);
        Assert.That(definition.Encode(float.NegativeInfinity), Is.Zero);
    }

    [Test]
    public void AdminChoicesHaveSeparateLabels()
    {
        Check<AdminOverlayAntagFormat>(CCVars.AdminOverlayAntagFormat);
        Check<AdminOverlayAntagSymbolStyle>(CCVars.AdminOverlaySymbolStyle);
        Check<AdminPlayerTabSymbolOption>(CCVars.AdminPlayerTabSymbolSetting);
        Check<AdminPlayerTabColorOption>(CCVars.AdminPlayerTabColorSetting);
        Check<AdminPlayerTabRoleTypeOption>(CCVars.AdminPlayerTabRoleSetting);

        static void Check<T>(CVarDef<string> cvar) where T : struct, Enum
        {
            var definition = new SettingsMetricDefinition(cvar);
            foreach (var name in Enum.GetNames<T>())
            {
                Assert.That(definition.Labels[definition.Encode(name)], Is.EqualTo(name));
            }
        }
    }
}
