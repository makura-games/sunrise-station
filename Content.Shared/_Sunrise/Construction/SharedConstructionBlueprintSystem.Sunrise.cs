using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Construction;

/// <summary>
/// Общая система управления очисткой инженерного чертежа с клиентским предсказанием.
/// </summary>
public sealed partial class SharedConstructionBlueprintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnGetAlternativeVerbs(Entity<ConstructionBlueprintComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !CanClear(ent))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => TryClear(ent, user),
            Text = Loc.GetString("construction-blueprint-verb-clear"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/delete.svg.192dpi.png"))
        });
    }

    /// <summary>
    /// Проверяет, можно ли очистить чертёж.
    /// </summary>
    /// <returns>Возвращает true, если в чертеже есть сохранённые записи.</returns>
    public bool CanClear(Entity<ConstructionBlueprintComponent> ent)
    {
        return ent.Comp.Entries.Count > 0;
    }

    /// <summary>
    /// Очищает все записи в чертеже и уведомляет пользователя.
    /// </summary>
    /// <returns>Возвращает true, если очистка выполнена успешно.</returns>
    public bool TryClear(Entity<ConstructionBlueprintComponent> ent, EntityUid user)
    {
        if (!CanClear(ent))
            return false;

        ent.Comp.Entries.Clear();
        Dirty(ent);

        if (_timing.IsFirstTimePredicted)
            _popup.PopupEntity(Loc.GetString("construction-blueprint-cleared"), user, user);

        return true;
    }
}
