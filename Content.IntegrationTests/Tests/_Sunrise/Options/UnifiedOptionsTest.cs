using System.IO;
using Content.Client._Sunrise.TTS;
using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.TTS;
using Robust.Shared.ContentPack;
using Robust.Shared.Audio.Components;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Client.Chat.UI;
using Content.Client._Sunrise.Popups;
using Robust.Shared.Configuration;
using System.Collections.Generic;
using System.Linq;
using Content.Client._Sunrise.Options.UI;
using Content.Client._Sunrise.Options.UI.Tabs;
using Content.Client.UserInterface.Systems.Chat;
using Robust.Shared.Map;
using Content.Client.Options.UI;
using Content.Client.Popups;
using Content.Shared._Sunrise.Popups;
using Content.Shared.Popups;
using Robust.Shared.GameObjects;
using Content.IntegrationTests.Tests._Sunrise.Surveys;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Sunrise.Options;

[TestFixture]
public sealed class UnifiedOptionsTest
{
    [Test]
    public async Task LegacyNumbersRemainSeparateFromIdenticalNotifications()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitPost(() =>
        {
            var entities = pair.Server.EntMan;
            var network = (IEntityNetworkManager) entities;
            var coords = entities.GetNetCoordinates(map.GridCoords);
            network.SendSystemNetworkMessage(new SunriseLegacyDamagePopupEvent(coords, -12, PopupType.MediumCautionFloating));
            network.SendSystemNetworkMessage(new SunriseLegacyDamagePopupEvent(coords, 5, PopupType.LargeGreen));
            network.SendSystemNetworkMessage(new PopupCoordinatesEvent("-12", PopupType.MediumCautionFloating, default, coords, 0));
        });
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            var messages = pair.Client.EntMan.System<PopupSystem>().WorldLabels;
            Assert.That(messages.Any(p => p.LegacyDamage && p.Text == "-12"), Is.True);
            Assert.That(messages.Any(p => p.LegacyDamage && p.Text == "+5"), Is.True);
            Assert.That(messages.Any(p => !p.LegacyDamage && p.Text == "-12"), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MainMenuDoesNotCreatePreviewsBeforeConnecting()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var client = pair.Client;
        OptionsMenu window = null!;
        await client.WaitPost(() =>
        {
            window = client.ResolveDependency<IUserInterfaceManager>().CreateWindow<OptionsMenu>();
            window.OpenCentered();
        });
        await pair.RunTicksSync(2);
        await SurveyWindowTest.ClickControl(pair, () => Descendants(window).OfType<Button>()
            .Single(b => b.Name == "SunriseScope"));
        foreach (var tab in new[] { 1, 2, 4, 5, 6 })
        {
            await client.WaitAssertion(() =>
            {
                var extra = Descendants(window).OfType<ExtraTab>().Single();
                Assert.That(extra.VisibleInTree, Is.True);
                extra.SectionTabs.CurrentTab = tab;
            });
            await pair.RunTicksSync(2);
            await client.WaitAssertion(() =>
            {
                var extra = Descendants(window).OfType<ExtraTab>().Single();
                Assert.That(Descendants(extra).OfType<PopupPreview>(), Is.Empty);
                Assert.That(Descendants(extra).OfType<ChatPreview>(), Is.Empty);
                Assert.That(Descendants(extra).OfType<SettingsWorldPreview>(), Is.Empty);
                Assert.That(Descendants(extra).Single(c => c.Name == "TtsVoiceTest").Visible, Is.False);
                Assert.That(Descendants(extra).Any(c => c.Name == "PlayPreview"), Is.False);
            });
        }

        await client.WaitPost(() => window.Close());
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CharacterPreviewReplacesPlayingVoiceAndIgnoresLateReplies()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var em = client.EntMan;
        byte[] data = null!;
        HashSet<EntityUid> before = null!;
        EntityUid first = default;

        HashSet<EntityUid> Playing()
        {
            var result = new HashSet<EntityUid>();
            var query = em.EntityQueryEnumerator<AudioComponent, IgnoreAudioModifiersComponent>();
            while (query.MoveNext(out var uid, out _, out _))
            {
                if (!em.IsQueuedForDeletion(uid))
                    result.Add(uid);
            }
            return result;
        }

        await client.WaitAssertion(() =>
        {
            var tts = em.System<TTSSystem>();
            using var input = client.ResolveDependency<IResourceManager>().ContentFileRead("/Audio/_Sunrise/Announcements/announce_dig.ogg");
            using var bytes = new MemoryStream();
            input.CopyTo(bytes);
            data = bytes.ToArray();

            before = Playing();
            tts.RequestPreviewTts("Hanson");
            em.EventBus.RaiseEvent(EventSource.Network, new TtsSampleEvent(1, data));
            first = Playing().Except(before).Single();
            tts.RequestPreviewTts("Hanson");
            Assert.That(em.IsQueuedForDeletion(first), Is.False);
            tts.Update(20f);
            Assert.That(tts.SampleCooldownSeconds, Is.Positive);
        });

        await Task.Delay(TimeSpan.FromSeconds(RequestTtsSampleEvent.CooldownSeconds + 0.1));
        await client.WaitAssertion(() =>
        {
            var tts = em.System<TTSSystem>();
            tts.RequestPreviewTts("Hanson");
            Assert.That(em.IsQueuedForDeletion(first), Is.True);
            tts.Update(20f);
            Assert.That(tts.SampleCooldownSeconds, Is.Positive);
        });

        await Task.Delay(TimeSpan.FromSeconds(RequestTtsSampleEvent.CooldownSeconds + 0.1));
        await client.WaitAssertion(() =>
        {
            var tts = em.System<TTSSystem>();
            tts.RequestPreviewTts("Hanson");
            // Повторные тики предсказания не должны исчерпать таймаут ответа.
            tts.Update(20f);
            em.EventBus.RaiseEvent(EventSource.Network, new TtsSampleEvent(2, data));
            Assert.That(Playing().Except(before), Is.Empty);
            em.EventBus.RaiseEvent(EventSource.Network, new TtsSampleEvent(3, data));
            Assert.That(Playing().Except(before).Count(), Is.EqualTo(1));
            tts.StopSample();
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TtsSourcesReportUnavailableWhenServerSynthesisIsDisabled()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Connected = true, Dirty = true });
        await SurveyWindowTest.ClearJoinWindows(pair);
        var client = pair.Client;
        OptionsMenu window = null!;
        await client.WaitPost(() =>
        {
            window = client.ResolveDependency<IUserInterfaceManager>().CreateWindow<OptionsMenu>();
            window.OpenCentered();
        });
        await pair.RunTicksSync(2);
        await SurveyWindowTest.ClickControl(pair, () => Descendants(window).OfType<Button>()
            .Single(b => b.Name == "SunriseScope"));
        await client.WaitPost(() => Descendants(window).OfType<ExtraTab>().Single().SectionTabs.CurrentTab = 4);
        await pair.RunTicksSync(2);
        foreach (var name in new[] { "TtsVoiceTest", "TtsRadioTest", "TtsAnnouncementTest" })
        {
            await client.WaitAssertion(() =>
            {
                var button = Descendants(window).OfType<Button>().Single(b => b.Name == name);
                var value = button.Parent!.Children.OfType<Label>().Single();
                var page = Descendants(window).Single(c => c.Name == "TtsPage");
                Assert.That(value.VisibleInTree, Is.True);
                Assert.That(value.GlobalPosition.X + value.Width, Is.LessThanOrEqualTo(button.GlobalPosition.X + 1));
                Assert.That(button.GlobalPosition.X + button.Width, Is.LessThanOrEqualTo(page.GlobalPosition.X + page.Width));
            });
            await SurveyWindowTest.ClickControl(pair, () => Descendants(window).OfType<Button>().Single(b => b.Name == name));
            await pair.RunTicksSync(8);
            await client.WaitAssertion(() =>
            {
                var status = Descendants(window).OfType<Label>().Single(c => c.Name == "TtsSampleStatus");
                Assert.That(status.VisibleInTree, Is.True);
                Assert.That(status.Text, Is.EqualTo(Loc.GetString("sunrise-settings-tts-unavailable")));
                var tests = Descendants(window).OfType<TtsSampleButton>().Where(b => b.VisibleInTree).ToArray();
                Assert.That(tests.Length, Is.EqualTo(3));
                Assert.That(tests.All(b => b.Disabled), Is.True);
                var active = tests.Single(b => b.Name == name);
                Assert.That(active.Text, Is.EqualTo(Loc.GetString("sunrise-settings-tts-speaking",
                    ("seconds", RequestTtsSampleEvent.CooldownSeconds))));
            });
            await Task.Delay(TimeSpan.FromSeconds(RequestTtsSampleEvent.CooldownSeconds + 0.1));
            await pair.RunTicksSync(2);
            await client.WaitAssertion(() =>
            {
                var button = Descendants(window).OfType<TtsSampleButton>().Single(b => b.Name == name);
                Assert.That(button.Disabled, Is.False);
                Assert.That(button.Text, Is.EqualTo(Loc.GetString("sunrise-settings-preview")));
            });
        }
        await client.WaitPost(() => window.Close());
        await pair.CleanReturnAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SearchOpensPopupSettingsAndPreviewIsRemovedOnClose(bool lobby)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = lobby, Connected = true, Dirty = true });
        if (lobby)
            await SurveyWindowTest.ClearJoinWindows(pair);
        var client = pair.Client;
        OptionsMenu window = null!;
        LineEdit search = null!;
        await client.WaitPost(() =>
        {
            window = client.ResolveDependency<IUserInterfaceManager>().CreateWindow<OptionsMenu>();
            window.OpenCentered();
            search = Descendants(window).OfType<LineEdit>().Single(e => e.Name == "SettingsSearch");
            search.SetText(Loc.GetString("sunrise-popup-settings-title")[..4], true);
            Assert.That(window.Tabs.VisibleInTree, Is.True);
        });
        await pair.RunTicksSync(2);
        await SurveyWindowTest.ClickControl(pair, () => Descendants(window).OfType<Button>()
            .Single(b => b.Name == "SunriseScope"));
        await client.WaitAssertion(() =>
        {
            Assert.That(search.Text, Is.Empty);
            search.SetText(Loc.GetString("sunrise-popup-settings-title")[..4], true);
            var extra = Descendants(window).OfType<ExtraTab>().Single();
            Assert.That(extra.Sidebar.GetChild(0).Visible, Is.False);
            Assert.That(extra.Sidebar.GetChild(1).Visible, Is.True);
            Assert.That(extra.VisibleInTree, Is.True);
            Assert.That(extra.SectionTabs.CurrentTab, Is.EqualTo(1));
            Assert.That(window.Tabs.VisibleInTree, Is.False);
            var preview = Descendants(extra.SectionTabs.GetChild(1)).OfType<PopupPreview>().Single();
            Assert.That(preview.VisibleInTree, Is.True);
            Assert.That(client.EntMan.GetComponent<TransformComponent>(preview.Scene.Subject).MapID, Is.Not.EqualTo(MapId.Nullspace));
            search.SetText(Loc.GetString("sunrise-popup-settings-scale"), true);
            Assert.That(extra.SectionTabs.CurrentTab, Is.EqualTo(1));
            search.SetText(string.Empty, true);
        });
        await pair.RunTicksSync(2);
        await SurveyWindowTest.ClickControl(pair, () => Descendants(window).OfType<Button>()
            .Single(b => b.Name == "PlayPreview"));
        await client.WaitAssertion(() =>
        {
            var popup = Descendants(window).OfType<PopupPreview>().Single();
            Assert.That(popup.Width, Is.GreaterThan(416));
            var page = (ScrollContainer) Descendants(window).OfType<ExtraTab>().Single().SectionTabs.GetChild(1);
            Assert.That(popup.Parent!.Parent!.Parent, Is.SameAs(page));
            Assert.That(popup.Parent.Parent.GetChild(0), Is.SameAs(popup.Parent));
            Assert.That(popup.GlobalPosition.Y, Is.GreaterThanOrEqualTo(page.GlobalPosition.Y));
            Assert.That(popup.GlobalPosition.Y + popup.Height, Is.LessThanOrEqualTo(page.GlobalPosition.Y + page.Height + 1),
                $"Scroll {page.VScroll} / {page.VScrollTarget}, preview height {popup.Height}");
            var config = client.ResolveDependency<IConfigurationManager>();
            popup.PlayText(new SunrisePopupSettings(config) { EnhancedEmotes = false });
            var bubble = Descendants(popup).OfType<TextSpeechBubble>().Single();
            Assert.That(bubble.PreviewProjection, Is.Not.Null);
            popup.PlayText(new SunrisePopupSettings(config) { EnhancedEmotes = true });
            Assert.That(Descendants(popup).OfType<SpeechBubble>(), Is.Empty);
            config.SetCVar(SunriseCCVars.PopupStylesSeparated, false);
            config.SetCVar(SunriseCCVars.DamagePopupsBackgroundOpacity, 0.6f);
            config.SetCVar(SunriseCCVars.PopupDuration, 1.5f);
            SunrisePopupSettings.SeparateStyles(config);
            Assert.That(config.GetCVar(SunriseCCVars.DamageDuration), Is.EqualTo(1.5f));
            Assert.That(config.GetCVar(SunriseCCVars.PopupTextOpacity), Is.EqualTo(0.6f));
            config.SetCVar(SunriseCCVars.PopupTextOpacity, 0.9f);
            config.SetCVar(SunriseCCVars.DamageAnimations, false);
            config.SetCVar(SunriseCCVars.PopupAnimations, true);
            config.SetCVar(SunriseCCVars.DamageAvoidOverlap, false);
            config.SetCVar(SunriseCCVars.PopupAvoidOverlap, true);
            config.SetCVar(SunriseCCVars.DamageDuration, 0.75f);
            config.SetCVar(SunriseCCVars.PopupTheme, "minimal");
            config.SetCVar(SunriseCCVars.DamageTheme, "pixel");
            SunrisePopupSettings.SeparateStyles(config);
            var live = client.EntMan.System<SunriseFloatingPopupSystem>().Settings;
            Assert.That(live.Opacity, Is.EqualTo(0.9f));
            Assert.That(live.DamageOpacity, Is.EqualTo(0.6f));
            Assert.That(live.Animations, Is.True);
            Assert.That(live.DamageAnimations, Is.False);
            Assert.That(live.AvoidOverlap, Is.True);
            Assert.That(live.DamageAvoidOverlap, Is.False);
            Assert.That(live.Duration, Is.EqualTo(1.5f));
            Assert.That(live.DamageDuration, Is.EqualTo(0.75f));
            Assert.That(live.Theme, Is.EqualTo(SunrisePopupTheme.Minimal));
            Assert.That(live.DamageTheme, Is.EqualTo(SunrisePopupTheme.Pixel));
            var uid = Descendants(window).OfType<SettingsWorldPreview>().Single().Subject;
            Assert.That(client.EntMan.EntityExists(uid), Is.True);
            var extra = Descendants(window).OfType<ExtraTab>().Single();
            extra.SectionTabs.CurrentTab = 5;
            Assert.That(client.EntMan.EntityExists(uid), Is.False);
            var barScene = Descendants(extra).OfType<SettingsWorldPreview>().Single();
            Assert.That(barScene.VisibleInTree, Is.True);
            var graphics = barScene.Graphics!;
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
            var saved = config.GetCVar(SunriseCCVars.ScreenBrightness);
            var brightness = Descendants(extra).OfType<OptionSlider>().Single(c => c.Name == "ScreenBrightnessSlider").Slider;
            brightness.Value = saved == brightness.MinValue ? brightness.MaxValue : brightness.MinValue;
            Assert.That(graphics.Post.Brightness, Is.EqualTo(brightness.Value));
            Assert.That(config.GetCVar(SunriseCCVars.ScreenBrightness), Is.EqualTo(saved));
            var radius = Descendants(extra).OfType<OptionSlider>().Single(c => c.Name == "LightBloomRadiusSlider").Slider;
            radius.Value = 23f;
            Assert.That(graphics.Post.BloomRadius, Is.EqualTo(23f));
            var rays = Descendants(extra).OfType<OptionSlider>().Single(c => c.Name == "GiRaysSlider").Slider;
            rays.Value = 18f;
            Assert.That(graphics.Gi.Rays, Is.EqualTo(18));
            Assert.That(graphics.Post.Preview, Is.True);
            Assert.That(graphics.Gi.Preview, Is.True);
            Assert.That(graphics.Steam.Frames, Is.Not.Empty);
            graphics.Steam.PreviewQuality = ParticleQualityLevel.High;
            graphics.Update(0.1f);
            graphics.Update(0.1f);
            Assert.That(graphics.Steam.Particles, Is.Not.Empty);
            graphics.Steam.PreviewQuality = ParticleQualityLevel.Off;
            for (var i = 0; i < 25; i++)
                graphics.Update(0.1f);
            Assert.That(graphics.Steam.Particles, Is.Empty);
            extra.SectionTabs.CurrentTab = 6;
            Assert.That(client.EntMan.EntityExists(barScene.Subject), Is.False);
            var chat = Descendants(extra).OfType<ChatPreview>().Single();
            Assert.That(chat.VisibleInTree, Is.True);
            Assert.That(client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().Chats, Does.Not.Contain(chat));
            chat.UpdateIcons(false, false);
            chat.UpdateIcons(true, true);
            Assert.That(chat.ChatInput.VisibleInTree, Is.True);
            Assert.That(chat.ChatWindowPanel.PanelOverride, Is.Not.Null);
            Assert.That(chat.ChatInput.ChannelSelector.Text, Is.Not.Null.And.Not.Empty);
            Assert.That(chat.ChatInput.EmojiButton?.VisibleInTree, Is.True);
            Assert.That(chat.Parent, Is.InstanceOf<PanelContainer>());
            Assert.That(Descendants(extra).OfType<SettingsWorldPreview>(), Is.Empty);
            Assert.That(Descendants(page).Any(c => c.Name == "EnhancedDamagePopups"), Is.False);
            extra.SectionTabs.CurrentTab = 2;
            var damage = Descendants(extra).OfType<PopupPreview>().Single();
            var damagePage = extra.SectionTabs.GetChild(2);
            Assert.That(Descendants(damagePage).Any(c => c.Name == "EnhancedDamagePopups"), Is.True);
            Assert.That(Descendants(damagePage).Any(c => c.Name == "EnhancedEmotePopups"), Is.False);
            foreach (var enhanced in new[] { true, false })
            {
                var settings = new SunrisePopupSettings(config) { EnhancedEmotes = false, EnhancedDamage = enhanced };
                foreach (var self in new[] { false, true })
                foreach (var structures in new[] { false, true })
                {
                    damage.PlayDamage(settings, self, structures);
                    Assert.That(damage.ShowsDamageOn(damage.Scene.Subject), Is.EqualTo(self));
                    Assert.That(damage.ShowsDamageOn(damage.Scene.Structure), Is.EqualTo(structures));
                    Assert.That(damage.ShowsDamageOn(damage.Scene.Neighbor), Is.True);
                    Assert.That(Descendants(damage).OfType<SpeechBubble>(), Is.Empty);
                }
            }

            var damageSubject = damage.Scene.Subject;
            Assert.That(client.EntMan.EntityExists(damageSubject), Is.True);
            window.Close();
            Assert.That(client.EntMan.EntityExists(damageSubject), Is.False);

            window.UpdateTabs();
            window.OpenCentered();
        });
        await pair.RunTicksSync(2);
        await SurveyWindowTest.ClickControl(pair, () => Descendants(window).OfType<Button>()
            .Single(b => b.Name == "GameScope"));
        await client.WaitAssertion(() =>
        {
            search.SetText(Loc.GetString("ui-options-vsync"), true);
            Assert.That(window.Tabs.VisibleInTree, Is.True);
            Assert.That(window.Tabs.CurrentTab, Is.EqualTo(1));
            window.Close();
        });
        await pair.CleanReturnAsync();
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
