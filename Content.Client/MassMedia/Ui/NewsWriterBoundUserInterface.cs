using Content.Shared._Sunrise.Photography; // Sunrise added - ссылки на снимки
using JetBrains.Annotations;
using Content.Shared.MassMedia.Systems;
using Content.Shared.MassMedia.Components;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client.MassMedia.Ui;

[UsedImplicitly]
public sealed class NewsWriterBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private NewsWriterMenu? _menu;
    private PhotoSelectorWindow? _selector; // Sunrise edit - вложения редактора новостей

    public NewsWriterBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {

    }

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<NewsWriterMenu>();

        _menu.ArticleEditorPanel.PublishButtonPressed += OnPublishButtonPressed;
        _menu.DeleteButtonPressed += OnDeleteButtonPressed;

        _menu.CreateButtonPressed += OnCreateButtonPressed;
        _menu.ArticleEditorPanel.ArticleDraftUpdated += OnArticleDraftUpdated;
        _menu.ArticleEditorPanel.RequestPhotosPressed += OnRequestPhotosPressed; // Sunrise edit - вложения редактора новостей

        SendMessage(new NewsWriterArticlesRequestMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        // Sunrise added start - вложения редактора новостей
        if (state is NewsWriterBoundUserInterfaceState cast)
        {
            _menu?.UpdateUI(cast.Articles, cast.PublishEnabled, cast.NextPublish, cast.DraftTitle, cast.DraftContent); // Sunrise edit - обновляем доступные данные статьи
            if (_menu != null)
            {
                _menu.ArticleEditorPanel.Photos = cast.DraftPhotos != null ? new List<PhotoLink>(cast.DraftPhotos) : new List<PhotoLink>();
                _menu.ArticleEditorPanel.UpdatePhotosUI();
            }
        }
        // Sunrise added end
    }

    // Sunrise added start - вложения редактора новостей
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is NewsWriterPhotosMessage photosMsg)
        {
            if (_selector != null && _selector.IsOpen)
            {
                _selector.Populate(photosMsg.Photos);
                return;
            }

            _selector = new PhotoSelectorWindow();
            _selector.PhotoSelected += link =>
            {
                if (_menu == null) return;
                if (_menu.ArticleEditorPanel.Photos.Count < 10 && !_menu.ArticleEditorPanel.Photos.Contains(link))
                {
                    _menu.ArticleEditorPanel.Photos.Add(link);
                    _menu.ArticleEditorPanel.UpdatePhotosUI();
                    OnArticleDraftUpdated(_menu.ArticleEditorPanel.TitleField.Text, Rope.Collapse(_menu.ArticleEditorPanel.ContentField.TextRope), _menu.ArticleEditorPanel.Photos);
                }
            };
            _selector.OnClose += () => _selector = null;
            _selector.Populate(photosMsg.Photos);
            _selector.OpenCentered();
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;

        _selector?.Close();
    }
    // Sunrise added end

    private void OnPublishButtonPressed()
    {
        var title = _menu?.ArticleEditorPanel.TitleField.Text.Trim() ?? "";
        if (_menu == null || title.Length == 0)
            return;

        var stringContent = Rope.Collapse(_menu.ArticleEditorPanel.ContentField.TextRope).Trim();

        if (stringContent.Length == 0)
            return;

        var name = title.Length <= SharedNewsSystem.MaxTitleLength
            ? title
            : $"{title[..(SharedNewsSystem.MaxTitleLength - 3)]}...";

        var content = stringContent.Length <= SharedNewsSystem.MaxContentLength
            ? stringContent
            : $"{stringContent[..(SharedNewsSystem.MaxContentLength - 3)]}...";


        SendMessage(new NewsWriterPublishMessage(name, content, _menu.ArticleEditorPanel.Photos)); // Sunrise edit - вложения редактора новостей
    }

    private void OnDeleteButtonPressed(int articleNum)
    {
        if (_menu == null)
            return;

        SendMessage(new NewsWriterDeleteMessage(articleNum));
    }

    private void OnCreateButtonPressed()
    {
        SendMessage(new NewsWriterRequestDraftMessage());
    }

    private void OnArticleDraftUpdated(string title, string content, List<PhotoLink>? photos) // Sunrise edit - вложения редактора новостей
    {
        SendMessage(new NewsWriterSaveDraftMessage(title, content, photos)); // Sunrise edit - вложения редактора новостей
    }

    // Sunrise added start - вложения редактора новостей
    private void OnRequestPhotosPressed()
    {
        SendMessage(new NewsWriterRequestPhotosMessage());
    }
    // Sunrise added end
}
