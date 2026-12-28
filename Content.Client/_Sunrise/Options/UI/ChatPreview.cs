using System.Globalization;
using Content.Client._Sunrise.ChatIcons;
using Content.Shared.Access.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Robust.Shared.Utility;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Options.UI;

internal sealed class ChatPreview : ChatBox
{
    private static readonly ProtoId<RadioChannelPrototype> MedicalChannel = "Medical";
    private static readonly ProtoId<JobPrototype> Doctor = "MedicalDoctor";
    private readonly IEntityManager _entities;
    private readonly EntityUid _kit;
    private readonly RadioChannelPrototype _channel;
    private (bool Job, bool Pointing)? _shown;

    public ChatPreview(IEntityManager entities) : base(false)
    {
        // Дочерние кнопки подписываются ещё в конструкторе. Пример не следит за игровыми каналами.
        var controller = UserInterfaceManager.GetUIController<ChatUIController>();
        controller.FilterableChannelsChanged -= ChatInput.FilterButton.Popup.SetChannels;
        controller.UnreadMessageCountsUpdated -= ChatInput.FilterButton.Popup.UpdateUnread;
        controller.SelectableChannelsChanged -= ChatInput.ChannelSelector.Popup.SetChannels;

        _entities = entities;
        _channel = IoCManager.Resolve<IPrototypeManager>().Index(MedicalChannel);
        _kit = entities.SpawnEntity("Medkit", MapCoordinates.Nullspace);
        AddStyleClass(SeparatedChatGameScreen.StyleClassChatOutput);
        MinSize = new(0, 192);
        ChatInput.ChannelSelector.UpdateChannelSelectButton(ChatSelectChannel.Radio, null, null);
        ChatInput.ToggleEmojiButton(true);
        ChatInput.Input.Editable = false;
        IgnoreInput(this);
    }

    private static void IgnoreInput(Control control)
    {
        control.MouseFilter = MouseFilterMode.Ignore;
        foreach (var child in control.Children)
            IgnoreInput(child);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        ChatUIController.ApplyChatWindowOpacity(ChatWindowPanel,
            IoCManager.Resolve<IConfigurationManager>().GetCVar(CCVars.ChatWindowOpacity));
    }

    public void UpdateIcons(bool job, bool pointing)
    {
        if (_shown == (job, pointing))
            return;

        _shown = (job, pointing);
        ClearChatContents();
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var role = prototypes.Index(Doctor);
        var color = _entities.System<SharedIdCardSystem>().GetJobColor(prototypes, role);
        var title = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(role.LocalizedName);
        var path = prototypes.Index(role.Icon).Icon switch
        {
            SpriteSpecifier.Texture texture => texture.TexturePath.CanonPath,
            SpriteSpecifier.Rsi rsi => $"{rsi.RsiPath.CanonPath}/{rsi.RsiState}.png",
            _ => "/Textures/Interface/Misc/job_icons.rsi/NoId.png",
        };
        var doctor = job
            ? Loc.GetString("texture-tag", ("path", path), ("scale", "3"))
            : $"[color={color}]{FormattedMessage.EscapeText($"[{title}] ")}[/color]";
        var sender = Loc.GetString("sunrise-settings-sender");
        var message = Loc.GetString("chat-radio-message-wrap",
            ("color", _channel.Color),
            ("fontType", "Default"),
            ("fontSize", 12),
            ("verb", Loc.GetString("chat-speech-verb-default")),
            ("channel", $"\\[{_channel.LocalizedName}\\]"),
            ("name", $"{doctor} {sender}"),
            ("message", Loc.GetString("sunrise-settings-radio")));
        AddLine(message, _channel.Color, ChatChannel.Radio);

        if (!pointing)
            return;

        var point = Loc.GetString("pointing-system-point-at-other", ("other", _entities.GetComponent<MetaDataComponent>(_kit).EntityName));
        var wrapped = _entities.System<PointIconsSystem>().FormatPoint(_kit, point, PopupType.Small);
        AddLine(wrapped, Color.White, ChatChannel.Emotes);
    }

    protected override void ExitedTree()
    {
        _entities.DeleteEntity(_kit);
        base.ExitedTree();
    }
}
