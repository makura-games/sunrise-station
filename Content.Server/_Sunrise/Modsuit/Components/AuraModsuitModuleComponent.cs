using Content.Server._Sunrise.Modsuit.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Modsuit.Components;

/// <summary>
/// Модуль, который держит вокруг владельца отдельную сущность: поле, свет или звук.
/// </summary>
[RegisterComponent]
[Access(typeof(AuraModsuitModuleSystem))]
public sealed partial class AuraModsuitModuleComponent : Component
{
    /// <summary>
    /// Прототип сущности, которая следует за владельцем.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Prototype;

    /// <summary>
    /// Созданная сущность, пока модуль работает.
    /// </summary>
    [ViewVariables]
    public EntityUid? Aura;
}
