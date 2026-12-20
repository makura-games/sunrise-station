using System.Threading;
using System.Threading.Tasks;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Players.RateLimiting;
using Content.Sunrise.Interfaces.Shared;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.SponsorInventory;

public sealed partial class SunriseInventorySystem
{
    private async Task PurchaseAsync(ICommonSession session, SunriseInventoryPurchaseRequestEvent ev)
    {
        var userId = session.UserId;
        if (!_cfg.GetCVar(SunriseCCVars.SponsorWindowEnabled) || _manager is not { } manager)
        {
            SendPurchaseFailure(session, SponsorInventoryPurchaseError.Unavailable);
            return;
        }

        if (_rateLimit.CountAction(session, PurchaseRateLimitKey) != RateLimitStatus.Allowed)
        {
            SendPurchaseFailure(session, SponsorInventoryPurchaseError.RateLimited);
            return;
        }

        if (!TryBuildPurchaseRequest(manager.Catalog, ev, out var request, out var error))
        {
            SendPurchaseFailure(session, error);
            return;
        }

        // Вторая покупка до ответа на первую отклоняется: иначе баланс тратился бы параллельно.
        if (!_purchasesInFlight.Add(userId))
        {
            SendPurchaseFailure(session, SponsorInventoryPurchaseError.Busy);
            return;
        }

        SponsorInventoryPurchaseResult result;
        try
        {
            result = await PurchaseWithRetriesAsync(manager, userId, request);
        }
        finally
        {
            _purchasesInFlight.Remove(userId);
        }

        // Исход неизвестен: перечитываем инвентарь, чтобы игрок увидел покупку, если она всё же прошла.
        if (result.Error == SponsorInventoryPurchaseError.OutcomeUnknown)
            RunGuarded(manager.RefreshAsync(userId, CancellationToken.None).AsTask(), "refresh after purchase", userId);

        if (IsConnected(session))
            RaiseNetworkEvent(new SunriseInventoryPurchaseResultEvent(result), session);
    }

    /// <summary>
    /// Отправляет покупку и при отсутствии ответа повторяет её с тем же ключом идемпотентности.
    /// Число попыток ограничено, после них исход считается неизвестным.
    /// </summary>
    private async Task<SponsorInventoryPurchaseResult> PurchaseWithRetriesAsync(
        IServerSponsorInventoryManager manager,
        NetUserId userId,
        SponsorInventoryPurchaseRequest request)
    {
        var timeout = TimeSpan.FromSeconds(Math.Max(1f, _cfg.GetCVar(SunriseCCVars.SponsorInventoryPurchaseTimeout)));
        var retries = Math.Max(0, _cfg.GetCVar(SunriseCCVars.SponsorInventoryPurchaseRetries));

        for (var attempt = 0; attempt <= retries; attempt++)
        {
            // Уже отправленный запрос мог пройти на сайте. При отключённом магазине не повторяем его.
            if (attempt > 0 && !_cfg.GetCVar(SunriseCCVars.SponsorWindowEnabled))
                break;

            using var cancel = new CancellationTokenSource(timeout);
            try
            {
                // WaitAsync страхует от реализации, которая не реагирует на отмену.
                var result = await manager.PurchaseAsync(userId, request, cancel.Token).AsTask().WaitAsync(cancel.Token);
                if (result.Error != SponsorInventoryPurchaseError.Timeout)
                    return result;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                Log.Error($"Sponsor inventory purchase attempt failed for {userId}: {e}");
            }

            Log.Warning(
                $"Sponsor inventory purchase {request.IdempotencyKey} for {userId} got no answer, attempt {attempt + 1} of {retries + 1}");
        }

        return SponsorInventoryPurchaseResult.Failed(SponsorInventoryPurchaseError.OutcomeUnknown);
    }

    private void SendPurchaseFailure(ICommonSession session, SponsorInventoryPurchaseError error)
    {
        RaiseNetworkEvent(
            new SunriseInventoryPurchaseResultEvent(SponsorInventoryPurchaseResult.Failed(error)),
            session);
    }

    private static bool TryBuildPurchaseRequest(
        SponsorInventoryCatalog catalog,
        SunriseInventoryPurchaseRequestEvent ev,
        out SponsorInventoryPurchaseRequest request,
        out SponsorInventoryPurchaseError error)
    {
        request = new SponsorInventoryPurchaseRequest();
        error = SponsorInventoryPurchaseError.InvalidRequest;

        var hasItem = !string.IsNullOrWhiteSpace(ev.ItemId);
        var hasPack = !string.IsNullOrWhiteSpace(ev.PackId);
        if (hasItem == hasPack)
            return false;

        if (ev.IdempotencyKey is not { Length: <= MaxIdempotencyKeyLength } key || !Guid.TryParse(key, out _))
            return false;

        if (hasItem)
        {
            if (!catalog.TryGetItem(ev.ItemId, out var item))
            {
                error = SponsorInventoryPurchaseError.UnknownItem;
                return false;
            }

            if (!item.Purchasable)
            {
                error = SponsorInventoryPurchaseError.ItemNotPurchasable;
                return false;
            }
        }

        if (hasPack && !catalog.TryGetPack(ev.PackId, out _))
        {
            error = SponsorInventoryPurchaseError.UnknownPack;
            return false;
        }

        request = new SponsorInventoryPurchaseRequest
        {
            ItemId = hasItem ? ev.ItemId : null,
            PackId = hasPack ? ev.PackId : null,
            IdempotencyKey = key,
        };
        error = SponsorInventoryPurchaseError.None;
        return true;
    }
}
