using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Client.Player;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Antags.Abductor;

public sealed partial class AbductorVictimIconSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;

    private static readonly StatusIconData VictimIcon = new()
    {
        Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/_Sunrise/Abductor/Interface/abductvictim.png")),
        VisibleToGhosts = false,
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AbductorVictimComponent, GetStatusIconsEvent>(OnGetStatusIcons);
    }

    private void OnGetStatusIcons(Entity<AbductorVictimComponent> ent, ref GetStatusIconsEvent args)
    {
        if (ent.Comp.WasImplanted && HasComp<AbductorComponent>(_player.LocalEntity))
            args.StatusIcons.Add(VictimIcon);
    }
}
