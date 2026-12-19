using Content.Server.EUI;
using Content.Shared._Sunrise.ClockworkCult.UI;
using Content.Shared.Eui;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

/// <summary>
/// Серверный EUI-диалог подтверждения призыва Сердца Ратвара на Алтаре Верующих.
/// </summary>
public sealed class ConfirmSummonHeartEui : BaseEui
{
    private readonly EntityUid _altarUid;
    private readonly EntityUid _shardUid;
    private readonly EntityUid _userUid;
    private readonly HeartOfRatvarSystem _heartSystem;
    private bool _handled;

    public EntityUid AltarUid => _altarUid;
    public EntityUid ShardUid => _shardUid;
    public EntityUid UserUid => _userUid;

    public ConfirmSummonHeartEui(
        EntityUid altarUid,
        EntityUid shardUid,
        EntityUid userUid,
        HeartOfRatvarSystem heartSystem)
    {
        _altarUid = altarUid;
        _shardUid = shardUid;
        _userUid = userUid;
        _heartSystem = heartSystem;
    }

    /// <summary>
    /// Принудительно закрывает EUI-диалог со стороны сервера без повторного вызова отмены.
    /// </summary>
    public void ForceClose()
    {
        if (_handled)
            return;

        _handled = true;
        if (Player != null)
            Close();
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (_handled)
            return;

        if (msg is not ConfirmSummonHeartChoiceMessage choice)
            return;

        _handled = true;

        if (Player?.AttachedEntity != _userUid)
        {
            _heartSystem.OnSummonHeartCancelled(_altarUid, _userUid, this, showPopup: false);
            Close();
            return;
        }

        if (choice.Button == ConfirmSummonHeartUiButton.Confirm)
            _heartSystem.TryCompleteSummonHeartWithShard(_altarUid, _shardUid, _userUid, this);
        else
            _heartSystem.OnSummonHeartCancelled(_altarUid, _userUid, this);

        Close();
    }

    public override void Closed()
    {
        base.Closed();

        if (_handled)
            return;

        _handled = true;
        _heartSystem.OnSummonHeartCancelled(_altarUid, _userUid, this, showPopup: false);
    }
}
