using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Options.UI;
using Content.Client._Sunrise.Options.UI.Tabs;
using Content.Client.Options.UI;
using Content.IntegrationTests.Pair;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Client.UserInterface.Controls;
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
            if (connected)
            {
                var barScene = Descendants(window).OfType<SettingsWorldPreview>().Single();
                signUid = barScene.Subject;
                var entities = client.EntMan;
                entities.System<AppearanceSystem>().FrameUpdate(0f);
                var sprites = entities.System<SpriteSystem>();
                var previewSystem = entities.System<SettingsPreviewSystem>();
                var sign = entities.GetComponent<SpriteComponent>(barScene.Subject);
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
                Assert.That(client.EntMan.EntityExists(uid), Is.False);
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
