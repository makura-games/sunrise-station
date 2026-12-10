public sealed partial class PaperBoundUserInterface
{
    /// <summary>
    /// Обновляет отображение подписей в открытом окне документа.
    /// </summary>
    public void RefreshSignatures()
    {
        _window?.RefreshSignaturesOnly();
    }

    /// <summary>
    /// Обрабатывает сообщения от сервера, связанные с расширенной логикой подписей бумаги.
    /// </summary>
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is PaperSaveRejectedMessage)
        {
            _window?.OnSaveRejected();
        }
    }
}
