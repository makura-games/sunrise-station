using Content.Shared._Sunrise.Paper;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC; 
using Robust.Shared.Localization;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Client.Paper.UI;

/// <summary>
/// Расширение окна бумаги для отображения подписей, пересчёта отступов текста и управления состоянием сохранения.
/// </summary>
public sealed partial class PaperWindow
{
    public EntityUid PaperEntity;
    private string? _lastServerText;
    private PaperComponent.PaperBoundUserInterfaceState? _lastState;
    private bool _isSaving;

    /// <summary>
    /// Сохраняет актуальное состояние интерфейса и сбрасывает блокировку кнопки сохранения при получении ответа от сервера.
    /// </summary>
    private void OnPopulateState(PaperComponent.PaperBoundUserInterfaceState state)
    {
        _lastState = state;

        if (_isSaving && state.Mode == PaperComponent.PaperAction.Read)
        {
            _isSaving = false;
            UpdateFillState();

            if (Rope.Collapse(Input.TextRope) == state.Text)
                _lastServerText = state.Text;
        }
    }

    /// <summary>
    /// Проверяет, есть ли в редакторе несохранённый черновик, который нельзя перезаписывать серверным текстом.
    /// </summary>
    private bool HasUnsavedDraft()
    {
        var currentInput = Rope.Collapse(Input.TextRope);
        return currentInput.Length > 0 && currentInput != _lastServerText;
    }

    /// <summary>
    /// Устанавливает флаг ожидания ответа сервера при отправке текста.
    /// </summary>
    private void StartSavingState()
    {
        _isSaving = true;
    }

    /// <summary>
    /// Разблокирует кнопку сохранения при отклонении запроса сервером.
    /// </summary>
    public void OnSaveRejected()
    {
        _isSaving = false;
        UpdateFillState();
    }

    /// <summary>
    /// Пересчитывает отображаемый текст документа с учётом нижнего отступа под печати и подписи.
    /// </summary>
    private void UpdateWrittenText(PaperComponent.PaperBoundUserInterfaceState state)
    {
        var isEditing = state.Mode == PaperComponent.PaperAction.Write;
        var msg = new FormattedMessage();
        msg.AddMarkupPermissive(GetDisplayText(state, isEditing));

        var signCount = 0;
        if (IoCManager.Resolve<IEntityManager>()
            .TryGetComponent<PaperSignComponent>(PaperEntity, out var signComp))
        {
            signCount = signComp.SignedBy.Count;
        }

        for (var i = 0; i <= (state.StampedBy.Count + signCount) * 3 + 1; i++)
        {
            msg.AddMarkupPermissive("\r\n");
        }

        WrittenTextLabel.SetMessage(msg, GetAllowedTags(), _writtenTextColor);
    }

    /// <summary>
    /// Обновляет плашки подписей, печатей и отступ текста в реальном времени без перезаписи черновика редактора.
    /// </summary>
    public void RefreshSignaturesOnly()
    {
        if (_lastState == null)
            return;

        UpdateWrittenText(_lastState);

        StampDisplay.RemoveAllChildren();
        StampDisplay.RemoveStamps();

        foreach (var stamper in _lastState.StampedBy)
        {
            StampDisplay.AddStamp(new StampWidget { StampInfo = stamper });
        }

        PopulateSignatures(PaperEntity);
    }

    private void PopulateSignatures(EntityUid paperUid)
    {
        var entMan = IoCManager.Resolve<IEntityManager>();
        if (!entMan.TryGetComponent<PaperSignComponent>(paperUid, out var signComp))
            return;

        foreach (var signer in signComp.SignedBy)
        {
            var widget = new StampWidget();
            widget.SetSignatureInfo(Loc.GetString("paper-sign-ui-entry", ("user", signer)), signComp.SignColor);
            StampDisplay.AddStamp(widget);
        }
    }
}
