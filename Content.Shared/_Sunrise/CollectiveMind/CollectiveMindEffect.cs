using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;

namespace Content.Shared._Sunrise.CollectiveMind;

/// <summary>
/// Базовое описание побочных эффектов речи в канале коллективного разума.
/// </summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class CollectiveMindEffect
{
    /// <summary>
    /// Необязательный список допуска говорящего для срабатывания эффекта.
    /// </summary>
    [DataField]
    public EntityWhitelist? SpeakerWhitelist;

    /// <summary>
    /// Необязательный список говорящих, для которых эффект запрещён.
    /// </summary>
    [DataField]
    public EntityWhitelist? SpeakerBlacklist;
}

/// <summary>
/// Вызывает локальный шёпот при отправке сообщения в коллективный разум.
/// </summary>
public sealed partial class CollectiveMindWhisperEffect : CollectiveMindEffect
{
    /// <summary>
    /// Необязательный список локализованных фраз для шёпота вместо сообщения.
    /// При пустом списке шепчет исходное сообщение коллективного разума.
    /// </summary>
    [DataField]
    public List<LocId> Phrases = new();

    /// <summary>
    /// Необязательный идентификатор поставщика акцента для побочного шёпота.
    /// </summary>
    [DataField]
    public string? Accent;

    /// <summary>
    /// Подавлять ли дублирующий административный лог шёпота.
    /// </summary>
    [DataField]
    public bool HideLog = true;

    /// <summary>
    /// Игнорировать ли запреты речи, например немоту, при шёпоте.
    /// </summary>
    [DataField]
    public bool IgnoreActionBlocker;
}

/// <summary>
/// Проигрывает звук у говорящего при сообщении в коллективный разум.
/// </summary>
public sealed partial class CollectiveMindSoundEffect : CollectiveMindEffect
{
    /// <summary>
    /// Звук в PVS вокруг говорящего.
    /// </summary>
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;
}

/// <summary>
/// Показывает попап в PVS говорящего при сообщении в коллективный разум.
/// </summary>
public sealed partial class CollectiveMindPopupEffect : CollectiveMindEffect
{
    /// <summary>
    /// Локализованное сообщение попапа для ближайших сущностей.
    /// Поддерживает аргумент <c>$entity</c>.
    /// </summary>
    [DataField(required: true)]
    public LocId Message = default!;

    /// <summary>
    /// Визуальный стиль попапа.
    /// </summary>
    [DataField]
    public PopupType PopupType = PopupType.Small;

    /// <summary>
    /// Показывать попап только при невозможности говорить, например из-за немоты.
    /// </summary>
    [DataField]
    public bool OnlyWhenMuted;
}
