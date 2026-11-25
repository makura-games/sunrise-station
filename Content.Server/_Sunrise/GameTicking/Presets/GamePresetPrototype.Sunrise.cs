// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking.Presets

{
    public sealed partial class GamePresetPrototype
    {
        [DataField]
        public List<string>? MapBlackList { get; private set; } = new();
    }
}
