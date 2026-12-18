using Content.Server.Codewords;
using System.Linq;
using Content.Shared._Sunrise.Traitor.Uplink;
using Content.Shared.FixedPoint;
using Content.Shared.PDA;
using Content.Shared.Radio.Components;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

// ReSharper disable once CheckNamespace
namespace Content.Server.Traitor.Uplink;

public sealed partial class UplinkSystem
{
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private IRobustRandom _sunriseRandom = default!;
    [Dependency] private CodewordSystem _sunriseCodewords = default!;

    private static readonly ProtoId<TagPrototype> SunriseUplinkTag = "SunriseUplink";
    private static readonly ProtoId<CodewordGeneratorPrototype> HeadsetCodephraseGenerator = "TraitorCodewordGenerator";
    private const int HeadsetCodephraseWordsCount = 2;

    /// <summary>
    /// Вариант носителя аплинка предателя.
    /// </summary>
    public enum TraitorUplinkCarrier
    {
        Pda,
        Headset,
        Implant,
        Random,
    }

    private bool ShouldSkipSunriseUplink(EntityUid? uplink)
    {
        return uplink is { } uid && _tag.HasTag(uid, SunriseUplinkTag);
    }

    /// <summary>
    /// Ищет предмет с указанным тегом в слотах инвентаря или руках персонажа.
    /// </summary>
    /// <returns>Найденная сущность или null.</returns>
    public EntityUid? FindUplinkByTag(EntityUid user, ProtoId<TagPrototype> tag)
    {
        if (_inventorySystem.TryGetContainerSlotEnumerator(user, out var containerSlotEnumerator))
        {
            while (containerSlotEnumerator.MoveNext(out var containerSlot))
            {
                if (containerSlot.ContainedEntity is not { } uplink)
                    continue;

                if (_tag.HasTag(uplink, tag))
                    return uplink;
            }
        }

        foreach (var item in _handsSystem.EnumerateHeld(user))
        {
            if (_tag.HasTag(item, tag))
                return item;
        }

        return null;
    }

    /// <summary>
    /// Настраивает валюту и владельца магазина аплинка.
    /// </summary>
    public void SetSunriseUplink(EntityUid user, EntityUid store, FixedPoint2 balance, bool giveDiscounts)
    {
        SetUplink(user, store, balance, giveDiscounts);
    }

    /// <summary>
    /// Ищет гарнитуру в слоте ушей или руках персонажа для встраивания аплинка.
    /// </summary>
    /// <returns>Сущность гарнитуры или null.</returns>
    public EntityUid? FindHeadsetUplinkTarget(EntityUid user)
    {
        if (_inventorySystem.TryGetSlotEntity(user, "ears", out var earItem)
            && !ShouldSkipSunriseUplink(earItem)
            && HasComp<HeadsetComponent>(earItem))
        {
            return earItem;
        }

        foreach (var item in _handsSystem.EnumerateHeld(user))
        {
            if (ShouldSkipSunriseUplink(item))
                continue;

            if (HasComp<HeadsetComponent>(item))
                return item;
        }

        return null;
    }

    private string GenerateHeadsetCodephrase()
    {
        var words = _sunriseCodewords.GenerateCodewords(HeadsetCodephraseGenerator);
        return string.Join(" ", words.Take(HeadsetCodephraseWordsCount));
    }

    /// <summary>
    /// Пытается встроить удалённый аплинк с кодовой фразой в гарнитуру персонажа.
    /// </summary>
    /// <returns>True, если аплинк успешно привязан к гарнитуре.</returns>
    public bool TryAddHeadsetUplink(
        EntityUid user,
        EntityUid storeEntity,
        FixedPoint2 balance,
        bool giveDiscounts,
        out string? codephrase)
    {
        codephrase = null;
        var headset = FindHeadsetUplinkTarget(user);
        if (headset == null)
            return false;

        SetUplink(user, storeEntity, balance, giveDiscounts);

        var remoteStore = EnsureComp<RemoteStoreComponent>(headset.Value);
        remoteStore.Store = storeEntity;
        Dirty(headset.Value, remoteStore);

        EnsureComp<UserInterfaceComponent>(headset.Value);
        EntityManager.System<SharedUserInterfaceSystem>()
            .SetUi(headset.Value, StoreUiKey.Key, new InterfaceData("StoreBoundUserInterface"));

        codephrase = GenerateHeadsetCodephrase();
        codephrase = GenerateHeadsetCodephrase();
        var headsetUplink = EnsureComp<HeadsetUplinkComponent>(headset.Value);
        headsetUplink.Codephrase = codephrase;
        Dirty(headset.Value, headsetUplink);

        if (_inventorySystem.TryGetSlotEntity(user, "ears", out var equippedEar) && equippedEar == headset.Value)
        {
            EnsureComp<WearingHeadsetUplinkComponent>(user).Headset = headset.Value;
        }

        return true;
    }
    /// <summary>
    /// Разрешает случайный выбор носителя в конкретный тип (КПК, гарнитура или имплант).
    /// </summary>
    /// <returns>Конкретный носитель аплинка.</returns>
    public TraitorUplinkCarrier ResolveTraitorUplinkCarrier(TraitorUplinkCarrier carrier)
    {
        if (carrier != TraitorUplinkCarrier.Random)
            return carrier;

        return _sunriseRandom.Pick(new[]
        {
            TraitorUplinkCarrier.Pda,
            TraitorUplinkCarrier.Headset,
            TraitorUplinkCarrier.Implant,
        });
    }

    /// <summary>
    /// Выдаёт аплинк с учётом выбранного игроком носителя (КПК, гарнитура, имплант или случайно).
    /// </summary>
    /// <returns>Результат установки аплинка и кодовая фраза (если аплинк в гарнитуре).</returns>
    public (AddUplinkResult Result, string? HeadsetCodephrase) AddSunriseTraitorUplink(
        EntityUid user,
        FixedPoint2 balance,
        TraitorUplinkCarrier carrier,
        out Note[]? code,
        bool giveDiscounts = false)
    {
        code = null;

        if (carrier == TraitorUplinkCarrier.Random)
        {
            carrier = _sunriseRandom.Pick(new[]
            {
                TraitorUplinkCarrier.Pda,
                TraitorUplinkCarrier.Headset,
                TraitorUplinkCarrier.Implant,
            });
        }

        if (carrier == TraitorUplinkCarrier.Implant)
        {
            var implantStore = Spawn(TraitorUplinkStore, MapCoordinates.Nullspace);
            if (TryImplantUplinkWithoutCatalogCost(user, implantStore, balance, giveDiscounts))
                return (AddUplinkResult.Implant, null);

            Del(implantStore);
            return (AddUplinkResult.Failure, null);
        }

        if (carrier == TraitorUplinkCarrier.Headset)
        {
            var headsetStore = Spawn(TraitorUplinkStore, MapCoordinates.Nullspace);
            if (TryAddHeadsetUplink(user, headsetStore, balance, giveDiscounts, out var codephrase))
                return (AddUplinkResult.Pda, codephrase);

            Del(headsetStore);
        }

        var pda = FindUplinkTarget(user);
        var defaultResult = AddUplink(user, balance, out code, pda, giveDiscounts: giveDiscounts, bindToPda: false);
        return (defaultResult, null);
    }

    private bool TryImplantUplinkWithoutCatalogCost(EntityUid user, EntityUid storeEntity, FixedPoint2 balance, bool giveDiscounts)
    {
        SetUplink(user, storeEntity, balance, giveDiscounts);
        var implant = _subdermalImplant.AddImplant(user, FallbackUplinkImplant);

        if (!HasComp<RemoteStoreComponent>(implant))
        {
            Log.Error($"Implant does not have the store component {implant}");
            return false;
        }

        return true;
    }
}
