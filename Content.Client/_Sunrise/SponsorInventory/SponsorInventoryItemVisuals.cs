using Content.Shared._Sunrise.GhostTheme;
using Content.Shared._Sunrise.Pets;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Sunrise.Interfaces.Shared;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Чем показать предмет каталога: сущностью, слоями спрайтов или ничем.
/// </summary>
public sealed class SponsorInventoryItemVisual
{
    public static readonly SponsorInventoryItemVisual None = new(null, Array.Empty<SpriteSpecifier>(), Color.White);

    public string? EntityPrototype { get; }

    public IReadOnlyList<SpriteSpecifier> Sprites { get; }

    public Color Color { get; }

    /// <summary>
    /// Отметка, которую интерфейс показывает на кукле; Sprites остаются для выгрузки.
    /// </summary>
    public string? Marking { get; init; }

    /// <summary>
    /// Картинка общая для всего вида, а не изображение самого предмета; в выгрузку не идёт.
    /// </summary>
    public bool IsKindIcon { get; init; }

    public bool IsEmpty => EntityPrototype == null && Sprites.Count == 0;

    public SponsorInventoryItemVisual(string? entityPrototype, IReadOnlyList<SpriteSpecifier> sprites, Color color)
    {
        EntityPrototype = entityPrototype;
        Sprites = sprites;
        Color = color;
    }
}

/// <summary>
/// Названия, описания и изображения предметов каталога по прототипам этой сборки игры.
/// </summary>
public sealed class SponsorInventoryItemVisuals
{
    private static readonly SpriteSpecifier VoiceIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/Emotes/vocal.png"));

    private readonly IPrototypeManager _prototype;
    private readonly ILocalizationManager _loc;

    public SponsorInventoryItemVisuals(IPrototypeManager prototype, ILocalizationManager loc)
    {
        _prototype = prototype;
        _loc = loc;
    }

    /// <summary>
    /// Название с сайта, иначе название прототипа, иначе идентификатор предмета; всегда с заглавной буквы.
    /// </summary>
    public string GetName(SponsorInventoryItemInfo item)
    {
        if (!string.IsNullOrWhiteSpace(item.Name))
            return SponsorInventoryUiText.CapitalizeName(item.Name);

        return TryGetPrototypeText(item.Kind, item.Prototype, out var name, out _) && name.Length > 0
            ? SponsorInventoryUiText.CapitalizeName(name)
            : item.Id;
    }

    public string GetDescription(SponsorInventoryItemInfo item)
    {
        if (!string.IsNullOrWhiteSpace(item.Description))
            return item.Description;

        return TryGetPrototypeText(item.Kind, item.Prototype, out _, out var description)
            ? description
            : string.Empty;
    }

    /// <summary>
    /// Название и описание из прототипа на языке клиента. false — прототипа указанного вида нет.
    /// </summary>
    public bool TryGetPrototypeText(
        SponsorInventoryItemKind kind,
        string prototypeId,
        out string name,
        out string description)
    {
        name = string.Empty;
        description = string.Empty;

        if (string.IsNullOrWhiteSpace(prototypeId))
            return false;

        switch (kind)
        {
            case SponsorInventoryItemKind.Equipment:
                if (!_prototype.TryIndex<EntityPrototype>(prototypeId, out var entity))
                    return false;

                name = entity.Name;
                description = entity.Description;
                return true;

            case SponsorInventoryItemKind.Species:
                if (!_prototype.TryIndex<SpeciesPrototype>(prototypeId, out var species))
                    return false;

                name = GetOptionalString(species.Name);
                return true;

            case SponsorInventoryItemKind.Marking:
                if (!_prototype.TryIndex<MarkingPrototype>(prototypeId, out var marking))
                    return false;

                name = GetOptionalString($"marking-{marking.ID}");
                return true;

            case SponsorInventoryItemKind.Voice:
                if (!_prototype.TryIndex<TTSVoicePrototype>(prototypeId, out var voice))
                    return false;

                name = GetOptionalString(voice.Name);
                return true;

            case SponsorInventoryItemKind.GhostTheme:
                if (!_prototype.TryIndex<GhostThemePrototype>(prototypeId, out var theme))
                    return false;

                name = GetOptionalString(theme.Name);
                return true;

            case SponsorInventoryItemKind.Pet:
                if (!_prototype.TryIndex<PetSelectionPrototype>(prototypeId, out var pet))
                    return false;

                name = GetOptionalString(pet.Name);
                description = GetOptionalString(pet.Description);

                // У питомца без своих строк берём текст его сущности.
                if (_prototype.TryIndex<EntityPrototype>(pet.PetEntity.Id, out var petEntity))
                {
                    if (name.Length == 0)
                        name = petEntity.Name;

                    if (description.Length == 0)
                        description = petEntity.Description;
                }

                return true;

            default:
                return false;
        }
    }

    public SponsorInventoryItemVisual GetVisual(SponsorInventoryItemInfo item)
    {
        return GetVisual(item.Kind, item.Prototype);
    }

    public SponsorInventoryItemVisual GetVisual(SponsorInventoryItemKind kind, string prototypeId)
    {
        if (string.IsNullOrWhiteSpace(prototypeId))
            return SponsorInventoryItemVisual.None;

        switch (kind)
        {
            case SponsorInventoryItemKind.Equipment:
                return FromEntity(prototypeId);

            case SponsorInventoryItemKind.Pet:
                return _prototype.TryIndex<PetSelectionPrototype>(prototypeId, out var pet)
                    ? FromEntity(pet.PetEntity.Id)
                    : SponsorInventoryItemVisual.None;

            case SponsorInventoryItemKind.Species:
                return _prototype.TryIndex<SpeciesPrototype>(prototypeId, out var species)
                    ? FromEntity(species.DollPrototype.Id)
                    : SponsorInventoryItemVisual.None;

            case SponsorInventoryItemKind.Marking:
                return _prototype.TryIndex<MarkingPrototype>(prototypeId, out var marking) && marking.Sprites.Count > 0
                    ? new SponsorInventoryItemVisual(null, marking.Sprites, Color.White) { Marking = marking.ID }
                    : SponsorInventoryItemVisual.None;

            case SponsorInventoryItemKind.Voice:
                return _prototype.HasIndex<TTSVoicePrototype>(prototypeId)
                    ? new SponsorInventoryItemVisual(null, new[] { VoiceIcon }, Color.White) { IsKindIcon = true }
                    : SponsorInventoryItemVisual.None;

            case SponsorInventoryItemKind.GhostTheme:
                return _prototype.TryIndex<GhostThemePrototype>(prototypeId, out var theme)
                    ? new SponsorInventoryItemVisual(null, new[] { theme.Sprite }, theme.SpriteColor)
                    : SponsorInventoryItemVisual.None;

            default:
                return SponsorInventoryItemVisual.None;
        }
    }

    private SponsorInventoryItemVisual FromEntity(string entityPrototype)
    {
        return _prototype.HasIndex<EntityPrototype>(entityPrototype)
            ? new SponsorInventoryItemVisual(entityPrototype, Array.Empty<SpriteSpecifier>(), Color.White)
            : SponsorInventoryItemVisual.None;
    }

    // Пустой ключ и ключ без перевода не должны попадать в интерфейс и выгрузку как текст.
    private string GetOptionalString(string? locId)
    {
        if (string.IsNullOrWhiteSpace(locId))
            return string.Empty;

        return _loc.TryGetString(locId, out var value) ? value : string.Empty;
    }
}
