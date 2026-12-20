using Content.Shared._Sunrise.EntityEffects.Effects;

namespace Content.Shared._Sunrise.ClockworkCult.Effects;

/// <summary>Обращает гуманоида через штатное управление ролью и принадлежностью культу.</summary>
public sealed partial class ClockworkConvertHumanoid : ConversionEntityEffect<ClockworkConvertHumanoid>;

/// <summary>Выполняет полную перековку борга.</summary>
public sealed partial class ClockworkConvertBorg : ConversionEntityEffect<ClockworkConvertBorg>;

/// <summary>Меняет принадлежность станционного ИИ и обслуживаемых им боргов.</summary>
public sealed partial class ClockworkConvertAi : ConversionEntityEffect<ClockworkConvertAi>;


