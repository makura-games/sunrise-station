using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared.ParcelWrap.Systems;

// Расширение системы посылок для размещения обёртки в свободной руке игрока.
public sealed partial class ParcelWrappingSystem
{
    [Dependency] private SharedHandsSystem _handsSunrise = default!;

    /// <summary>
    /// Спавнит обёртку распакованной посылки, пытается положить её в свободную руку игрока
    /// или оставляет на полу с привязкой к сетке/карте.
    /// </summary>
    /// <param name="user">Игрок, распаковывающий посылку.</param>
    /// <param name="trashProto">Прототип обёртки посылки.</param>
    /// <param name="parcelCoords">Локальные координаты посылки до отсоединения.</param>
    private void SpawnUnwrapTrashInHandOrDrop(EntityUid? user, EntProtoId trashProto, EntityCoordinates parcelCoords)
    {
        var trash = PredictedSpawnAtPosition(trashProto, parcelCoords);
        if (user == null || !_handsSunrise.TryPickupAnyHand(user.Value, trash))
        {
            _transform.SetCoordinates(trash, parcelCoords);
            _transform.AttachToGridOrMap(trash);
        }
    }
}
