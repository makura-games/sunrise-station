namespace Content.Shared._Sunrise.Fluids;

/// <summary>Состав или объём раствора лужи изменился, в том числе при полном осушении.</summary>
[ByRefEvent]
public readonly record struct PuddleSolutionChangedEvent;
