// ReSharper disable once CheckNamespace
namespace Content.Client.Paper.UI;


public sealed partial class PaperBoundUserInterface
{
    /// <summary>
    /// Расширение интерфейса бумаги для обновления подписей и обработки отклонения сохранения текста.
    /// </summary>
    
    /// <summary>
    /// Обновляет отображение подписей в открытом окне документа.
    /// </summary>
    public void RefreshSignatures()
    {
        _window?.RefreshSignaturesOnly();
    }

    /// <summary>
    /// Разблокирует кнопку сохранения в открытом окне документа при отказе сервера.
    /// </summary>
    public void HandleSaveRejected()
    {
        _window?.OnSaveRejected();
    }
}
