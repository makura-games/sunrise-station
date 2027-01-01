using Content.Shared._Sunrise.Photography; // Sunrise edit - ссылки на снимки
using Content.Shared.MassMedia.Systems;
using Robust.Shared.Serialization;

namespace Content.Shared.MassMedia.Components;

[Serializable, NetSerializable]
public enum NewsWriterUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class NewsWriterBoundUserInterfaceState : BoundUserInterfaceState
{
    public readonly NewsArticle[] Articles;
    public readonly bool PublishEnabled;
    public readonly TimeSpan NextPublish;
    public readonly string DraftTitle;
    public readonly string DraftContent;
    public readonly List<PhotoLink>? DraftPhotos; // Sunrise edit - ссылки на снимки

    public NewsWriterBoundUserInterfaceState(NewsArticle[] articles, bool publishEnabled, TimeSpan nextPublish, string draftTitle, string draftContent, List<PhotoLink>? draftPhotos = null) // Sunrise edit - состояние без переключателя отправки
    {
        Articles = articles;
        PublishEnabled = publishEnabled;
        NextPublish = nextPublish;
        DraftTitle = draftTitle;
        DraftContent = draftContent;
        DraftPhotos = draftPhotos; // Sunrise edit - ссылки на снимки
    }
}

[Serializable, NetSerializable]
public sealed class NewsWriterPublishMessage : BoundUserInterfaceMessage
{
    public readonly string Title;
    public readonly string Content;
    public readonly List<PhotoLink>? Photos; // Sunrise edit - ссылки на снимки


    public NewsWriterPublishMessage(string title, string content, List<PhotoLink>? photos = null) // Sunrise edit - ссылки на снимки
    {
        Title = title;
        Content = content;
        Photos = photos; // Sunrise edit - ссылки на снимки
    }
}

[Serializable, NetSerializable]
public sealed class NewsWriterDeleteMessage : BoundUserInterfaceMessage
{
    public readonly int ArticleNum;

    public NewsWriterDeleteMessage(int num)
    {
        ArticleNum = num;
    }
}

[Serializable, NetSerializable]
public sealed class NewsWriterArticlesRequestMessage : BoundUserInterfaceMessage
{
}

[Serializable, NetSerializable]
public sealed class NewsWriterSaveDraftMessage : BoundUserInterfaceMessage
{
    public readonly string DraftTitle;
    public readonly string DraftContent;
    public readonly List<PhotoLink>? DraftPhotos; // Sunrise edit - ссылки на снимки

    public NewsWriterSaveDraftMessage(string draftTitle, string draftContent, List<PhotoLink>? draftPhotos = null) // Sunrise edit - ссылки на снимки
    {
        DraftTitle = draftTitle;
        DraftContent = draftContent;
        DraftPhotos = draftPhotos; // Sunrise edit - ссылки на снимки
    }
}

[Serializable, NetSerializable]
public sealed class NewsWriterRequestDraftMessage : BoundUserInterfaceMessage
{
}

// Sunrise added start - выбор снимков для статьи
[Serializable, NetSerializable]
public sealed class NewsWriterRequestPhotosMessage : BoundUserInterfaceMessage
{
}

[Serializable, NetSerializable]
public sealed class NewsWriterPhotosMessage : BoundUserInterfaceMessage
{
    public readonly List<PhotoEntry> Photos;

    public NewsWriterPhotosMessage(List<PhotoEntry> photos)
    {
        Photos = photos;
    }
}
// Sunrise added end
