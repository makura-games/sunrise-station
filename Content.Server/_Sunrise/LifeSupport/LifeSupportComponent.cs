using Content.Shared.Atmos;

namespace Content.Server._Sunrise.LifeSupport;

/// <summary>
/// Даёт дышать тем, кто стоит рядом под крышей прямо на земле планеты. Воздух там один на всю карту,
/// поэтому обычные раздатчики и герметичные стены ничего не меняют.
/// </summary>
[RegisterComponent, Access(typeof(LifeSupportSystem))]
public sealed partial class LifeSupportComponent : Component
{
    /// <summary>
    /// Чем дышат рядом с установкой. Неизменяемая смесь не кончается.
    /// </summary>
    [DataField(required: true)]
    public GasMixture Air = new();

    /// <summary>
    /// На сколько тайлов хватает установки.
    /// </summary>
    [DataField]
    public float Range = 3f;
}
