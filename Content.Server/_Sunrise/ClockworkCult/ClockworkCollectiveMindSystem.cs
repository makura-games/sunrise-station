using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared.Speech.EntitySystems;

namespace Content.Server._Sunrise.ClockworkCult;

/// <summary>
/// Поставщик культового акцента для необязательных эффектов коллективного разума.
/// </summary>
public sealed partial class ClockworkCollectiveMindSystem : EntitySystem
{
    [Dependency] private RatvarianLanguageSystem _language = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CollectiveMindTransformWhisperEvent>(OnTransformWhisper);
    }

    private void OnTransformWhisper(ref CollectiveMindTransformWhisperEvent args)
    {
        if (args.Accent == "Ratvarian")
            args.Message = _language.Accentuate(args.Message);
    }
}
