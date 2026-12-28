using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Options.UI;
using Content.Client._Sunrise.Options.UI.Tabs;
using Content.Client._Sunrise.Shaders.Bloom;
using Content.Client.Options.UI;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Input;
using Content.IntegrationTests.Pair;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Options;

[TestFixture]
public sealed class UnifiedOptionsTest
{
    [TestCase(false, false)]
    [TestCase(true, true)]
    [TestCase(true, false)]
    public async Task SearchAndPreviewLifecycle(bool connected, bool lobby)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = connected,
            InLobby = lobby,
            Dirty = true,
        });
        var client = pair.Client;
        OptionsMenu window = null!;
        LineEdit search = null!;
        await client.WaitPost(() =>
        {
            if (lobby)
                client.ResolveDependency<IConfigurationManager>().SetCVar(SunriseCCVars.LightBloomEnabled, false);
            window = client.ResolveDependency<IUserInterfaceManager>().CreateWindow<OptionsMenu>();
            window.OpenCentered();
            search = Descendants(window).OfType<LineEdit>().Single(e => e.Name == "SettingsSearch");
            search.SetText(Loc.GetString("ui-options-vsync"), true);
            Assert.That(window.Tabs.CurrentTab, Is.EqualTo(1));
        });
        await pair.RunTicksSync(2);
        CheckBox damage = null!;
        CheckBox self = null!;
        var initialDamage = false;
        var savedSelf = false;
        await ClickControl(pair, () => Descendants(window).OfType<Button>().Single(b => b.Name == "SunriseScope"));
        await client.WaitAssertion(() =>
        {
            Assert.That(search.Text, Is.Empty);
            var extra = Descendants(window).OfType<ExtraTab>().Single();
            Assert.That(extra.VisibleInTree, Is.True);
            Assert.That(window.Tabs.VisibleInTree, Is.False);
            var damageTitle = Loc.GetString("sunrise-popup-settings-numbers");
            search.SetText(damageTitle, true);
            Assert.That(TabContainer.GetTabTitle(extra.SectionTabs.GetChild(1)), Is.EqualTo(damageTitle));
            Assert.That(extra.SectionTabs.CurrentTab, Is.EqualTo(1));
            Assert.That(extra.Sidebar.GetChild(0).Visible, Is.False);
            Assert.That(extra.Sidebar.GetChild(1).Visible, Is.True);

            damage = Descendants(extra).OfType<CheckBox>().Single(c => c.Name == "DamageOverlayEnableCheckBox");
            self = Descendants(extra).OfType<CheckBox>().Single(c => c.Name == "DamageOverlaySelfCheckBox");
            initialDamage = damage.Pressed;
            savedSelf = self.Pressed;
        });
        await pair.RunTicksSync(2);
        for (var i = 0; i < 2; i++)
        {
            await ClickControl(pair, () => damage);
            await client.WaitAssertion(() =>
            {
                Assert.That(damage.Pressed, Is.EqualTo(i == 0 ? !initialDamage : initialDamage));
                Assert.That(self.Disabled, Is.EqualTo(!damage.Pressed));
                Assert.That(self.Pressed, Is.EqualTo(savedSelf));
            });
        }

        await client.WaitAssertion(() =>
        {
            search.SetText(Loc.GetString("ui-options-light-bloom-enable"), true);
            Assert.That(Descendants(window).OfType<SettingsWorldPreview>().Count(), Is.EqualTo(connected ? 1 : 0));
        });
        await pair.RunTicksSync(2);
        await client.WaitAssertion(() =>
        {
            EntityUid? signUid = null;
            MapId previewMap = default;
            var overlays = client.ResolveDependency<IOverlayManager>();
            if (connected)
            {
                var barScene = Descendants(window).OfType<SettingsWorldPreview>().Single();
                signUid = barScene.Subject;
                var entities = client.EntMan;
                entities.System<AppearanceSystem>().FrameUpdate(0f);
                var sprites = entities.System<SpriteSystem>();
                var previewSystem = entities.System<SettingsPreviewSystem>();
                var sign = entities.GetComponent<SpriteComponent>(barScene.Subject);
                previewMap = entities.GetComponent<TransformComponent>(barScene.Subject).MapID;
                var lighting = entities.System<LightingOverlaySystem>();
                Assert.That(overlays.HasOverlay<PointLightingOverlay>(), Is.True);
                var original = overlays.AllOverlays.ToArray();
                var gameStrength = lighting.GetStrength(MapId.Nullspace);
                var previewStrength = gameStrength > 0.5f ? 0.25f : 0.75f;
                barScene.SetStrength(previewStrength);
                Assert.That(lighting.GetStrength(previewMap), Is.EqualTo(previewStrength));
                Assert.That(lighting.GetStrength(MapId.Nullspace), Is.EqualTo(gameStrength));
                Assert.That(overlays.AllOverlays, Is.EqualTo(original));
                var initialTime = sign[0].AnimationTime;
                // При 150 кадрах клиента в секунду на кадр сцены приходится пять обновлений.
                for (var frame = 0; frame < 5; frame++)
                {
                    previewSystem.UpdateSceneSprites(barScene.Subject);
                    sprites.FrameUpdate(1f / 150f);
                }
                Assert.That(sign[0].AnimationTime - initialTime, Is.EqualTo(1f / 30f).Within(0.0001f));
            }

            search.SetText(Loc.GetString("ui-options-chat-icons-enable"), true);
            if (signUid is { } uid)
            {
                Assert.That(client.EntMan.EntityExists(uid), Is.False);
                var lighting = client.EntMan.System<LightingOverlaySystem>();
                Assert.That(lighting.GetStrength(previewMap), Is.EqualTo(lighting.GetStrength(MapId.Nullspace)));
                var enabled = client.ResolveDependency<IConfigurationManager>().GetCVar(SunriseCCVars.LightBloomEnabled);
                Assert.That(overlays.HasOverlay<PointLightingOverlay>(), Is.EqualTo(enabled));
            }
            Assert.That(Descendants(window).OfType<SettingsWorldPreview>(), Is.Empty);
            Assert.That(Descendants(window).OfType<ChatPreview>().Count(), Is.EqualTo(connected ? 1 : 0));
        });
        await pair.RunTicksSync(2);
        await client.WaitAssertion(() =>
        {
            window.Close();
            Assert.That(Descendants(window).OfType<ChatPreview>(), Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LegacyTabsAndBloomValue()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        OptionsMenu window = null!;
        Button apply = null!;
        CheckBox damage = null!;
        OptionSlider strength = null!;
        await client.WaitAssertion(() =>
        {
            var cfg = client.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(SunriseCCVars.LightBloomEnabled, true);
            cfg.SetCVar(SunriseCCVars.LightBloomStrength, 1.5f);
            window = client.ResolveDependency<IUserInterfaceManager>().CreateWindow<OptionsMenu>();
            window.OpenCentered();
            var extra = Descendants(window).OfType<ExtraTab>().Single();

            window.SelectCommandTab(0);
            Assert.That(extra.VisibleInTree, Is.True);
            for (var tab = 1; tab <= 5; tab++)
            {
                window.SelectCommandTab(tab);
                Assert.That(window.Tabs.VisibleInTree, Is.True);
                Assert.That(window.Tabs.CurrentTab, Is.EqualTo(tab - 1));
            }

            window.Tabs.SetTabVisible(5, false);
            window.SelectCommandTab(6);
            Assert.That(window.Tabs.CurrentTab, Is.EqualTo(4));
            window.Tabs.SetTabVisible(5, true);
            window.SelectCommandTab(6);
            Assert.That(window.Tabs.CurrentTab, Is.EqualTo(5));

            window.SelectCommandTab(0);
            extra.SectionTabs.CurrentTab = 1;
            damage = Descendants(extra).OfType<CheckBox>().Single(c => c.Name == "DamageOverlayEnableCheckBox");
            apply = Descendants(extra.Control).OfType<Button>().Single(b => b.Name == "ApplyButton");
            strength = Descendants(extra).OfType<OptionSlider>().Single(c => c.Name == "LightBloomStrengthSlider");
            Assert.That(strength.Slider.Value, Is.EqualTo(1f));
            Assert.That(apply.Disabled, Is.True);
        });
        await pair.RunTicksSync(2);
        await ClickControl(pair, () => damage);
        await ClickControl(pair, () => apply);
        await client.WaitAssertion(() =>
        {
            var cfg = client.ResolveDependency<IConfigurationManager>();
            Assert.That(cfg.GetCVar(SunriseCCVars.DamageOverlayEnable), Is.EqualTo(damage.Pressed));
            Assert.That(cfg.GetCVar(SunriseCCVars.LightBloomStrength), Is.EqualTo(1.5f));
            Descendants(window).OfType<ExtraTab>().Single().SectionTabs.CurrentTab = 4;
            strength.Slider.Value = 0.5f;
        });
        await pair.RunTicksSync(2);
        await ClickControl(pair, () => apply);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.ResolveDependency<IConfigurationManager>().GetCVar(SunriseCCVars.LightBloomStrength),
                Is.EqualTo(0.5f));
            window.Close();
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RebindingFirstSlotKeepsSecondCombination()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var client = pair.Client;
        var function = ContentKeyFunctions.ToggleStanding;
        OptionsMenu window = null!;
        Button first = null!;
        await client.WaitPost(() =>
        {
            var input = client.ResolveDependency<IInputManager>();
            foreach (var binding in input.GetKeyBindings(function).ToArray())
                input.RemoveBinding(binding);
            input.RegisterBinding(new KeyBindingRegistration { Function = function, BaseKey = Keyboard.Key.F });
            input.RegisterBinding(new KeyBindingRegistration
            {
                Function = function,
                BaseKey = Keyboard.Key.G,
                Mod1 = Keyboard.Key.Shift,
                Priority = 3,
                CanRepeat = true,
            });
            window = client.ResolveDependency<IUserInterfaceManager>().CreateWindow<OptionsMenu>();
            window.OpenCentered();
            window.SelectCommandTab(0);
            Descendants(window).OfType<ExtraTab>().Single().SectionTabs.CurrentTab = 6;
            var bindings = Descendants(window).OfType<SunriseKeyRebindTab>().Single();
            var row = Descendants(bindings).OfType<SettingsRow>().Single(r =>
                r.GetChild(0) is RichTextLabel label && label.Text == Loc.GetString("ui-options-function-toggle-standing"));
            first = Descendants(row).OfType<Button>().First();
        });
        await pair.RunTicksSync(2);
        await ClickControl(pair, () => first);
        await client.WaitPost(() =>
            client.ResolveDependency<IInputManager>().KeyUp(new KeyEventArgs(Keyboard.Key.R, false, false, false, false, false, 0)));
        await pair.RunTicksSync(2);
        await client.WaitAssertion(() =>
        {
            var bindings = client.ResolveDependency<IInputManager>().GetKeyBindings(function);
            Assert.That(bindings.Count, Is.EqualTo(2));
            Assert.That(bindings[0].BaseKey, Is.EqualTo(Keyboard.Key.R));
            Assert.That(bindings[1].BaseKey, Is.EqualTo(Keyboard.Key.G));
            Assert.That(bindings[1].Mod1, Is.EqualTo(Keyboard.Key.Shift));
            Assert.That(bindings[1].Priority, Is.EqualTo(3));
            Assert.That(bindings[1].CanRepeat, Is.True);
            window.Close();
        });
        await pair.CleanReturnAsync();
    }

    private static async Task ClickControl(TestPair pair, Func<Control> getButton)
    {
        Control button = null!;
        ScreenCoordinates point = default;
        Vector2 relativePos = default;
        Vector2 relativePixelPos = default;
        await pair.Client.WaitPost(() =>
        {
            button = getButton();
            point = new ScreenCoordinates(button.GlobalPixelPosition + button.PixelSize / 2, button.Window?.Id ?? default);
            relativePos = point.Position / button.UIScale - button.GlobalPosition;
            relativePixelPos = point.Position - button.GlobalPixelPosition;
        });
        foreach (var direction in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await pair.Client.DoGuiEvent(button, new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick,
                direction,
                point,
                false,
                relativePos,
                relativePixelPos));
            await pair.RunTicksSync(1);
        }
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }
}
