using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Client._Sunrise.Sheetlets;
using Content.Client.Stylesheets;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared.Inventory;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.SponsorInventory;

public sealed partial class InventoryWindow
{
    private const string TooltipHeadingColor = "#d7c7a5";
    private const string TooltipTextMutedColor = "#9eb4c1";
    private const string TooltipTextColor = "#d8dde3";
    private const string TooltipGoodColor = "#72d979";
    private const string TooltipWarningColor = "#d7b45f";
    private const string TooltipBadColor = "#e45f5f";
    private const string TooltipSeparator = " \u00b7 ";
    private const string TooltipGoodStatus = "good";
    private const string TooltipBadStatus = "bad";
    private const string TooltipWarningStatus = "warning";

    private string? GetSlotPrototype(string slot)
    {
        if (_previewDummy == null)
            return null;

        if (!_inventory.TryGetSlotEntity(_previewDummy.Value, slot, out var entity))
            return null;

        return _entManager.GetComponent<MetaDataComponent>(entity.Value).EntityPrototype?.ID;
    }

    private string GetSlotLabel(SlotDefinition slot)
    {
        if (TryGetPocketIndex(slot.Name, out var pocketIndex))
            return Loc.GetString("sunrise-inventory-slot-pocket", ("index", pocketIndex));

        var locKey = slot.Name switch
        {
            "outerClothing" => "sunrise-inventory-slot-outer-clothing",
            _ => $"sunrise-inventory-slot-{slot.Name.ToLowerInvariant()}",
        };

        if (_loc.TryGetString(locKey, out var localized))
            return localized;

        return string.IsNullOrWhiteSpace(slot.DisplayName)
            ? slot.Name
            : slot.DisplayName;
    }

    private string GetSlotLabel(string slot)
    {
        if (_slotLabels.TryGetValue(slot, out var label))
            return label;

        if (TryGetPocketIndex(slot, out var pocketIndex))
            return Loc.GetString("sunrise-inventory-slot-pocket", ("index", pocketIndex));

        return slot;
    }

    private static bool TryGetPocketIndex(string slotName, out int index)
    {
        const string pocketPrefix = "pocket";
        if (slotName.StartsWith(pocketPrefix, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(slotName.AsSpan(pocketPrefix.Length), out index))
        {
            return true;
        }

        index = 0;
        return false;
    }

    private void SetPreviewRotation(Direction direction)
    {
        // SpriteView берёт для сторон света только чётные направления, а поворот предпросмотра хранится шагами Direction.
        CharacterPreview.OverrideDirection = (Direction)((int)direction % 4 * 2);
    }


    private static string GetPlacementText(InventoryPaletteEntry entry)
    {
        if (entry.TargetSlots.Count > 0 && entry.BagPrototypes.Count > 0 && entry.CanPlaceInBag)
            return Loc.GetString("sunrise-inventory-placement-slot-bag");

        if (entry.TargetSlots.Count > 0)
            return Loc.GetString("sunrise-inventory-placement-slot");

        if (entry.BagPrototypes.Count > 0 && entry.CanPlaceInBag)
            return Loc.GetString("sunrise-inventory-placement-bag");

        return Loc.GetString("sunrise-inventory-placement-no-bag");
    }

    private static string GetSourceText(InventoryPaletteEntrySource source)
    {
        return Loc.GetString(source == InventoryPaletteEntrySource.Sponsor
            ? "sunrise-inventory-source-sponsor"
            : "sunrise-inventory-source-loadout");
    }

    private static FormattedMessage BuildPaletteTooltip(InventoryPaletteEntry entry)
    {
        var message = new FormattedMessage();
        AddTooltipColoredText(message, entry.Name, TooltipHeadingColor, bold: true);

        // Подсказка в rich text: в требованиях бывает разметка проверок и иконки статуса.
        AddTooltipMetaLine(message, entry);

        if (!string.IsNullOrWhiteSpace(entry.OwnershipInfo))
        {
            message.PushNewline();
            message.AddMarkupPermissive(entry.OwnershipInfo);
        }

        if (entry.GroupMaxLimit != null)
        {
            message.PushNewline();
            var limit = Loc.GetString(
                "sunrise-inventory-bag-group-count",
                ("selected", entry.GroupSelectedCount),
                ("max", entry.GroupMaxLimit.Value));
            var limitLabel = StripTooltipLabel(Loc.GetString("sunrise-inventory-tooltip-limit"));
            var limitColor = entry.GroupSelectedCount >= entry.GroupMaxLimit.Value
                ? TooltipWarningColor
                : TooltipTextMutedColor;
            AddTooltipColoredText(message, $"{limitLabel}: {limit}", limitColor);
        }

        if (!string.IsNullOrWhiteSpace(entry.Description))
        {
            message.PushNewline();
            message.PushNewline();
            AddTooltipColoredText(message, entry.Description, TooltipTextColor);
        }

        if (!string.IsNullOrWhiteSpace(entry.Requirements))
        {
            message.PushNewline();
            message.PushNewline();
            message.AddMarkupPermissive(entry.Requirements);
        }

        if (entry.Selected && !entry.CanRemove)
        {
            message.PushNewline();
            AddTooltipStatusMarker(message, enabled: true, statusType: TooltipWarningStatus, color: TooltipWarningColor);
            message.AddText(Loc.GetString("sunrise-inventory-loadout-required"));
        }

        return message;
    }

    private static void AddTooltipMetaLine(FormattedMessage message, InventoryPaletteEntry entry)
    {
        var parts = new List<string>
        {
            GetSourceText(entry.Source),
            GetPlacementText(entry),
        };

        if (!string.IsNullOrWhiteSpace(entry.GroupName))
            parts.Add(entry.GroupName);

        message.PushNewline();
        message.PushNewline();
        AddTooltipColoredText(message, string.Join(TooltipSeparator, parts), TooltipTextMutedColor);
    }

    private static void AddTooltipStatusMarker(
        FormattedMessage message,
        bool enabled,
        string? statusType = null,
        string? color = null)
    {
        message.AddMarkupOrThrow(GetTooltipStatusMarkerMarkup(enabled, statusType, color));
    }

    private static string GetTooltipStatusMarkerMarkup(
        bool enabled,
        string? statusType = null,
        string? color = null)
    {
        statusType ??= enabled ? TooltipGoodStatus : TooltipBadStatus;
        color ??= enabled ? TooltipGoodColor : TooltipBadColor;
        return $"[sinvstatus type=\"{statusType}\" color=\"{color}\" /] ";
    }

    private static string GetTooltipRequirementLine(string text, bool enabled)
    {
        return GetTooltipStatusMarkerMarkup(enabled) + FormattedMessage.EscapeText(text);
    }

    private static string GetTooltipRequirementMarkupLine(string markup, bool enabled)
    {
        return GetTooltipStatusMarkerMarkup(enabled) + markup;
    }

    private static void AddTooltipColoredText(FormattedMessage message, string text, string color, bool bold = false)
    {
        var escapedText = FormattedMessage.EscapeText(text);
        var boldStart = bold ? "[bold]" : string.Empty;
        var boldEnd = bold ? "[/bold]" : string.Empty;
        message.AddMarkupOrThrow($"[color={color}]{boldStart}{escapedText}{boldEnd}[/color]");
    }

    private static string StripTooltipLabel(string label)
    {
        return label.Trim().TrimEnd(':');
    }

    private static string GetSlotTexturePath(string textureName)
    {
        return textureName.StartsWith("Slots/", StringComparison.Ordinal)
            ? textureName
            : $"Slots/{textureName}";
    }

    private bool TryGetSponsorItem(string itemId, [NotNullWhen(true)] out SponsorInventoryItemInfo? item)
    {
        return _sponsorInventory.Catalog.TryGetItem(itemId, out item) &&
               item.Kind == SponsorInventoryItemKind.Equipment;
    }

    private HashSet<string> GetAvailablePets(ICommonSession? localSession)
    {
        if (localSession != null &&
            _sponsors != null &&
            _sponsors.TryGetPets(localSession.UserId, out var availablePets))
        {
            return availablePets.ToHashSet();
        }

        return new HashSet<string>();
    }

    private string GetSponsorItemName(SponsorInventoryItemInfo item)
    {
        return item.Name ?? GetEntityName(item.Prototype, item.Id);
    }

    private string GetEntityDescription(string entityPrototype)
    {
        return _prototype.TryIndex<EntityPrototype>(entityPrototype, out var prototype)
            ? prototype.Description
            : string.Empty;
    }

    private string GetEntityName(EntityUid entity)
    {
        return _entManager.GetComponent<MetaDataComponent>(entity).EntityName;
    }

    private string GetEntityName(string entityPrototype, string fallback)
    {
        return _prototype.TryIndex<EntityPrototype>(entityPrototype, out var prototype)
            ? prototype.Name
            : fallback;
    }

    private static string GetLoadoutRequirements(bool enabled, FormattedMessage? reason)
    {
        return enabled
            ? GetTooltipRequirementLine(Loc.GetString("sunrise-inventory-requirement-loadout"), enabled: true)
            : GetTooltipRequirementMarkupLine(
                reason?.ToMarkup() ?? FormattedMessage.EscapeText(Loc.GetString("sunrise-inventory-requirement-unavailable-short")),
                enabled: false);
    }

    private string GetSponsorRequirements(SponsorInventoryItemInfo item, string? reason, bool placementUnavailable)
    {
        var lines = new List<string>();

        // Доступ к предмету даёт только действующая запись владения, каким бы способом она ни была получена.
        var available = _sponsorInventory.Ownership.IsItemAvailable(item.Id);
        var hasFailedRequirement = !available;
        lines.Add(GetTooltipRequirementLine(
            Loc.GetString(available
                ? "sunrise-inventory-requirement-available"
                : "sunrise-inventory-requirement-not-available"),
            available));

        if (HasSponsorItemUsageRestrictions(item))
        {
            var jobAllowed = SunriseInventoryValidation.IsUsageAllowed(item, CurrentJobId, _prototype);
            hasFailedRequirement |= !jobAllowed;
            lines.Add(GetTooltipRequirementLine(
                Loc.GetString(jobAllowed
                    ? "sunrise-inventory-requirement-job-allowed"
                    : "sunrise-inventory-requirement-job-unavailable"),
                jobAllowed));
        }

        if (reason != null && (placementUnavailable || !hasFailedRequirement))
            lines.Add(GetTooltipRequirementLine(
                Loc.GetString("sunrise-inventory-requirement-unavailable", ("reason", reason)),
                enabled: false));

        return string.Join("\n", lines);
    }

    // Строки подсказки спонсорского предмета: редкость с областью действия и по строке на каждую запись владения.
    private string GetSponsorOwnershipInfo(SponsorInventoryItemInfo item)
    {
        var rarityColor = SponsorInventoryPalette.GetRarityColor(item.Rarity).ToHex();
        var rarity = FormattedMessage.EscapeText(SponsorInventoryUiText.GetRarityName(item.Rarity));
        var scope = FormattedMessage.EscapeText(SponsorInventoryUiText.GetScopeText(item.Network));
        var lines = new List<string>
        {
            $"[color={rarityColor}]{rarity}[/color][color={TooltipTextMutedColor}]{TooltipSeparator}{scope}[/color]",
        };

        var ownership = _sponsorInventory.Ownership;
        foreach (var entry in ownership.GetEntries(item.Id))
        {
            var suspended = entry.Status == SponsorInventoryEntryStatus.Suspended;
            if (!suspended && !ownership.IsEntryActive(entry))
                continue;

            var text = Loc.GetString(
                "sunrise-inventory-tooltip-entry",
                ("source", SponsorInventoryUiText.GetSourceName(entry.Source)),
                ("ownership", suspended
                    ? SponsorInventoryUiText.GetSuspendedText(entry.PlaytimeLocked, _sponsorInventory.PlaytimeProgress)
                    : SponsorInventoryUiText.GetOwnershipText(entry)));
            var color = suspended ? TooltipWarningColor : TooltipTextMutedColor;
            lines.Add($"[color={color}]{FormattedMessage.EscapeText(text)}[/color]");
        }

        return string.Join("\n", lines);
    }

    private static bool HasSponsorItemUsageRestrictions(SponsorInventoryItemInfo item)
    {
        return item.Usage.Jobs.Length > 0 ||
               item.Usage.Departments.Length > 0 ||
               item.Usage.ExcludeJobs.Length > 0;
    }

    private void AddPaletteInfo(string locId)
    {
        ItemPalette.AddChild(new Label
        {
            Text = Loc.GetString(locId),
            StyleClasses = { StyleClass.LabelSubText },
            Margin = new Thickness(8)
        });
    }

    private static TextureButton CreateRemoveButton(Action onPressed, string tooltip)
    {
        var button = new TextureButton
        {
            StyleClasses = { StyleClassWindowCloseButton },
            SetWidth = 18,
            SetHeight = 18,
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Top,
            Margin = new Thickness(0, -3, -3, 0),
            ToolTip = Loc.GetString(tooltip),
            MouseFilter = MouseFilterMode.Stop,
            ModulateSelfOverride = Color.DarkRed
        };

        button.OnPressed += _ => onPressed();
        return button;
    }

    private void ClearPreviewDummy()
    {
        if (_previewDummy != null)
            _entManager.DeleteEntity(_previewDummy.Value);

        _previewDummy = null;
        _sponsorBagPreviewItems.Clear();
    }

    private void ClearDragGhost()
    {
        _dragGhost?.Orphan();
        _dragGhost = null;
    }
}
