// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking.Presets

{
    public sealed partial class GamePresetPrototype
    {
        /// <summary>
        /// Содержит список ID карт, для последующего их исключения при выборе карт.
        /// </summary>
        [DataField]
        public List<string>? MapBlackList { get; private set; } = new();
    }
}
