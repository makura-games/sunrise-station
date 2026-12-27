namespace Content.Server._Sunrise.Silicons;

/// <summary>Логический родитель борга — сам ИИ, а не его сменяемое ядро.</summary>
[RegisterComponent]
public sealed partial class BorgAiParentComponent : Component
{
    [DataField]
    public EntityUid Parent;

    public string? LastName;
    public string? LastModel;
    public EntityUid? LastModule;
    public bool WasConnected;
}
