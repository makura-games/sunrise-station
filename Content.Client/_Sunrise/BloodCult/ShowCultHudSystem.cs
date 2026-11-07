using Content.Shared._Sunrise.BloodCult.Components;
using Content.Shared.Antag;
using Content.Shared.StatusIcon.Components;
using Robust.Client.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.BloodCult;

public sealed partial class ShowCultHudSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BloodCultistComponent, GetStatusIconsEvent>(OnGetStatusIconsEvent);
    }

    private void OnGetStatusIconsEvent(Entity<BloodCultistComponent> ent, ref GetStatusIconsEvent args)
    {
        var localEntity = _player.LocalEntity;
        if (!HasComp<ShowAntagIconsComponent>(localEntity) && !HasComp<BloodCultistComponent>(localEntity))
            return;

        if (ProtoMan.TryIndex(ent.Comp.StatusIcon, out var iconPrototype))
            args.StatusIcons.Add(iconPrototype);
    }
}
