using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult.UI;

/// <summary>
/// Кнопки окна подтверждения призыва Сердца Ратвара на Алтаре Верующих.
/// </summary>
[Serializable, NetSerializable]
public enum ConfirmSummonHeartUiButton
{
    Cancel,
    Confirm,
}

/// <summary>
/// Сообщение выбора игрока в диалоге подтверждения призыва Сердца Ратвара.
/// </summary>
[Serializable, NetSerializable]
public sealed class ConfirmSummonHeartChoiceMessage : EuiMessageBase
{
    public readonly ConfirmSummonHeartUiButton Button;

    public ConfirmSummonHeartChoiceMessage(ConfirmSummonHeartUiButton button)
    {
        Button = button;
    }
}
