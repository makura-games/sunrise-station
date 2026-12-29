using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Construction;

/// <summary>
/// Общая система для предсказания очистки инженерного чертежа через контекстное меню.
/// </summary>
public sealed partial class SharedConstructionBlueprintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ConstructionBlueprintComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAlternativeVerbs);
    }

    private void OnGetAlternativeVerbs(Entity<ConstructionBlueprintComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Entries.Count == 0)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Act = () =>
            {
                ent.Comp.Entries.Clear();
                Dirty(ent);

                if (_timing.IsFirstTimePredicted)
                    _popup.PopupEntity(Loc.GetString("construction-blueprint-cleared"), user, user);
            },
            Text = Loc.GetString("construction-blueprint-verb-clear"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/delete.svg.192dpi.png"))
        });
    }
}
