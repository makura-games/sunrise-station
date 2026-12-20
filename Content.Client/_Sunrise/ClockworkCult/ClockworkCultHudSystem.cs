using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Antag;
using Content.Shared.StatusIcon.Components;
using Robust.Client.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.ClockworkCult;

public sealed partial class ClockworkCultHudSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkCultistComponent, GetStatusIconsEvent>(OnGetStatusIcons);
    }

    private void OnGetStatusIcons(Entity<ClockworkCultistComponent> ent, ref GetStatusIconsEvent args)
    {
        var localEntity = _player.LocalEntity;
        if (!HasComp<ShowAntagIconsComponent>(localEntity) && !HasComp<ClockworkCultistComponent>(localEntity))
            return;

        if (_proto.TryIndex(ent.Comp.StatusIcon, out var icon))
            args.StatusIcons.Add(icon);
    }
}
