using System.Diagnostics.CodeAnalysis;
using Content.Client.Guidebook.Richtext;
using Content.Shared._Sunrise.Laws;
using Content.Shared._Sunrise.SunriseCCVars;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Guidebook.Controls;

[UsedImplicitly]
public sealed partial class GuideCorporateLawEmbed : BoxContainer, IDocumentTag
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IConfigurationManager _config = default!;

    private static readonly Color DefaultSectionColor = Color.FromHex("#00d4ff");

    public GuideCorporateLawEmbed()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 8;
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = this;

        var defaultLawset = _config.GetCVar(SunriseCCVars.CorporateLawSet);
        if (string.IsNullOrWhiteSpace(defaultLawset))
            defaultLawset = "StandardCorporateLaw";

        var lawsetId = args.GetValueOrDefault("Lawset", defaultLawset);
        if (!_prototypeManager.TryIndex<CorporateLawsetPrototype>(lawsetId, out var lawset))
            return false;

        // 1. Общие положения (ОПРС, ОПРА, общие сроки)
        if (lawset.Provisions.Count > 0)
            BuildSection(Loc.GetString("corplaw-section-general"), DefaultSectionColor, lawset.Provisions);

        // 2. Смягчающие и отягчающие обстоятельства
        if (lawset.Circumstances.Count > 0)
            BuildSection(Loc.GetString("corplaw-section-circumstances"), Color.FromHex("#ffd60a"), lawset.Circumstances);

        // 3. Категории статей (1xx - 6xx)
        foreach (var sectionId in lawset.Articles)
        {
            if (!_prototypeManager.TryIndex(sectionId, out var section))
                continue;

            BuildSection(Loc.GetString(section.Title), section.Color ?? DefaultSectionColor, section.Entries);
        }

        return true;
    }

    private void BuildSection(string sectionTitle, Color sectionColor, List<ProtoId<CorporateLawPrototype>> entries)
    {
        var headerStyle = new StyleBoxFlat
        {
            BackgroundColor = sectionColor.WithAlpha(0.08f),
            BorderColor = sectionColor.WithAlpha(0.4f),
            BorderThickness = new Thickness(0, 0, 0, 2),
            ContentMarginLeftOverride = 12,
            ContentMarginRightOverride = 12
        };

        var sectionHeading = new CollapsibleHeading
        {
            StyleBoxOverride = headerStyle,
            MinHeight = 36
        };
        sectionHeading.Label.Visible = false;

        var richTitle = new RichTextLabel
        {
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0)
        };
        richTitle.SetMessage(FormattedMessage.FromMarkupOrThrow(
            $"[color={sectionColor.ToHex()}][bold]{sectionTitle}[/bold][/color]"));

        if (sectionHeading.ChildCount > 0 && sectionHeading.GetChild(0) is BoxContainer box)
            box.AddChild(richTitle);

        var sectionBody = new CollapsibleBody { HorizontalExpand = true };
        var sectionContent = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(4, 4, 4, 8),
            SeparationOverride = 6
        };
        sectionBody.AddChild(sectionContent);

        foreach (var entryId in entries)
        {
            if (!_prototypeManager.TryIndex(entryId, out var entry))
                continue;

            var articleHeaderStyle = new StyleBoxFlat
            {
                BackgroundColor = sectionColor.WithAlpha(0.15f),
                BorderColor = sectionColor.WithAlpha(0.8f),
                BorderThickness = new Thickness(4, 0, 0, 0),
                ContentMarginLeftOverride = 12,
                ContentMarginRightOverride = 8
            };

            var entryHeading = new CollapsibleHeading
            {
                StyleBoxOverride = articleHeaderStyle,
                MinHeight = 32,
                Margin = new Thickness(8, 2, 0, 0)
            };
            entryHeading.Label.Visible = false;

            var titleLoc = Loc.GetString(entry.Title);
            var titleText = string.IsNullOrEmpty(entry.LawIdentifier)
                ? titleLoc
                : $"[bold]{entry.LawIdentifier}[/bold] {titleLoc}";

            if (entry.BaseSentence > 0)
                titleText += " " + Loc.GetString("guide-corporate-law-base-sentence", ("minutes", entry.BaseSentence));

            var articleRichTitle = new RichTextLabel
            {
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            };
            articleRichTitle.SetMessage(FormattedMessage.FromMarkupOrThrow(titleText));

            if (entryHeading.ChildCount > 0 && entryHeading.GetChild(0) is BoxContainer articleBox)
                articleBox.AddChild(articleRichTitle);

            var entryBody = new CollapsibleBody { HorizontalExpand = true };

            var bodyStyle = new StyleBoxFlat
            {
                BackgroundColor = sectionColor.WithAlpha(0.05f),
                BorderColor = sectionColor.WithAlpha(0.3f),
                BorderThickness = new Thickness(4, 0, 0, 0),
                ContentMarginLeftOverride = 12,
                ContentMarginBottomOverride = 8,
                ContentMarginTopOverride = 4
            };

            var entryContentPanel = new PanelContainer
            {
                PanelOverride = bodyStyle,
                Margin = new Thickness(8, 0, 0, 2),
                HorizontalExpand = true
            };

            var entryContent = new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                HorizontalExpand = true
            };

            entryContentPanel.AddChild(entryContent);
            entryBody.AddChild(entryContentPanel);

            var entryDesc = new RichTextLabel
            {
                HorizontalExpand = true,
                Margin = new Thickness(4, 4, 8, 4)
            };
            entryDesc.SetMessage(FormattedMessage.FromMarkupOrThrow(Loc.GetString(entry.Description)));
            entryContent.AddChild(entryDesc);

            var entryCollapsible = new Collapsible(entryHeading, entryBody);
            sectionContent.AddChild(entryCollapsible);

            entryHeading.OnPressed += _ => entryCollapsible.BodyVisible = !entryCollapsible.BodyVisible;
        }

        var sectionCollapsible = new Collapsible(sectionHeading, sectionBody);
        AddChild(sectionCollapsible);

        sectionHeading.OnPressed += _ => sectionCollapsible.BodyVisible = !sectionCollapsible.BodyVisible;
    }
}
