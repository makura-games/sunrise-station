using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Weather;

/// <summary>
/// Собирает защиту от погоды с моба и надетых на него вещей.
/// </summary>
public sealed partial class WeatherProtectionSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    [Dependency] private EntityQuery<ClothingComponent> _clothingQuery = default!;
    [Dependency] private EntityQuery<InventoryComponent> _inventoryQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WeatherProtectionComponent, ExaminedEvent>(OnExamined);

        Subs.SubscribeWithRelay<WeatherProtectionComponent, GetWeatherProtectionEvent>(OnGetProtection, held: false);
    }

    private void OnExamined(Entity<WeatherProtectionComponent> ent, ref ExaminedEvent args)
    {
        // Врождённая защита моба при осмотре не видна, а вне планеты о погоде говорить незачем
        if (!_clothingQuery.HasComp(ent) || !_gridQuery.HasComp(Transform(args.Examiner).MapUid))
            return;

        foreach (var (weather, coefficient) in ent.Comp.Coefficients)
        {
            var value = (int) MathF.Round((1f - coefficient) * 100f);
            if (value <= 0 || !ProtoMan.Resolve(weather, out var prototype))
                continue;

            args.PushMarkup(Loc.GetString("sunrise-weather-protection-examine",
                ("weather", prototype.Name),
                ("value", value)));
        }
    }

    private void OnGetProtection(Entity<WeatherProtectionComponent> ent, ref GetWeatherProtectionEvent args)
    {
        if (ent.Comp.Coefficients.TryGetValue(args.Weather, out var coefficient))
            args.Coefficient *= coefficient;
    }

    /// <summary>
    /// Множитель, с которым погода действует на цель: 1 без защиты, 0 при полной защите.
    /// </summary>
    /// <param name="target">Моб под открытым небом.</param>
    /// <param name="weather">Прототип сущности погоды.</param>
    public float GetCoefficient(EntityUid target, EntProtoId weather)
    {
        var ev = new GetWeatherProtectionEvent(weather);
        RaiseLocalEvent(target, ref ev);

        if (_inventoryQuery.TryComp(target, out var inventory))
            _inventory.RelayEvent((target, inventory), ref ev);

        return ev.Coefficient;
    }
}

/// <summary>
/// Направляется на моба и надетые на него вещи, чтобы узнать, насколько слабее на него действует погода.
/// </summary>
/// <param name="Weather">Прототип сущности погоды.</param>
[ByRefEvent]
public record struct GetWeatherProtectionEvent(EntProtoId Weather) : IInventoryRelayEvent
{
    /// <summary>
    /// Множитель действия погоды. Обработчики умножают его на своё значение.
    /// </summary>
    public float Coefficient = 1f;

    public SlotFlags TargetSlots => SlotFlags.WITHOUT_POCKET;
}
