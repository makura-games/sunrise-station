// ReSharper disable once CheckNamespace
namespace Content.Server.PowerSink;

public sealed partial class PowerSinkComponent
{
    /// <summary>
    /// Взрывается ли поглотитель после полного заряда батареи.
    /// </summary>
    [DataField]
    public bool ExplodeOnFullCharge = true;
}
