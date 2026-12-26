using Content.Shared.Examine;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;

/// <summary>Управляет встроенным стволом и его боеприпасами.</summary>
public sealed partial class UnderbarrelGunSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;

    /// <summary>Контейнер внутреннего ствола винтовки.</summary>
    public const string ContainerId = "sunrise-underbarrel";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<UnderbarrelGunComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<UnderbarrelGunComponent, InteractUsingEvent>(OnInteractUsing, before: [typeof(SharedGunSystem)]);
        SubscribeLocalEvent<UnderbarrelGunComponent, UnderbarrelAltFireEvent>(OnAltFire);
        SubscribeLocalEvent<UnderbarrelGunComponent, GetVerbsEvent<AlternativeVerb>>(OnToggleVerb);
        SubscribeLocalEvent<UnderbarrelGunComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<UnderbarrelLauncherComponent, ShotAttemptedEvent>(OnShotAttempted);
        CommandBinds.Builder
            .Bind(UnderbarrelKeyFunctions.ToggleBreech, InputCmdHandler.FromDelegate(HandleToggleBreech, handle: false, outsidePrediction: false))
            .Register<UnderbarrelGunSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<UnderbarrelGunSystem>();
    }

    private void HandleToggleBreech(ICommonSession? session)
    {
        if (session?.AttachedEntity is not { } user || _hands.GetActiveItem(user) is not { } rifle ||
            !TryComp<UnderbarrelGunComponent>(rifle, out var underbarrel))
            return;
        TryToggleBreech((rifle, underbarrel), user);
    }

    private void OnMapInit(Entity<UnderbarrelGunComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer)
            return;

        var slot = _containers.EnsureContainer<ContainerSlot>(ent, ContainerId);
        var launcher = slot.ContainedEntity;
        if (launcher == null && !TrySpawnInContainer(ent.Comp.LauncherPrototype, ent, ContainerId, out launcher))
            return;

        if (launcher == null)
            return;

        EnsureComp<UnderbarrelLauncherComponent>(launcher.Value);
        ent.Comp.LauncherEntity = launcher;
        Dirty(ent);
        UpdateAppearance(ent);
    }

    private void OnInteractUsing(Entity<UnderbarrelGunComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled && TryLoad(ent, args.Used, args.User))
            args.Handled = true;
    }

    private void OnToggleVerb(Entity<UnderbarrelGunComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.BreechOpen ? "underbarrel-close-breech" : "underbarrel-open-breech"),
            Act = () => TryToggleBreech(ent, user),
        });
    }

    private void OnAltFire(Entity<UnderbarrelGunComponent> ent, ref UnderbarrelAltFireEvent args)
    {
        if (!_combat.IsInCombatMode(args.User) || _hands.GetActiveItem(args.User) != ent.Owner)
            return;

        args.Handled = true;
        TryAltFire(ent, args.User, args.Coordinates, args.Target);
    }

    /// <summary>Проверяет доступность внутреннего ствола для альтернативного выстрела.</summary>
    public bool CanAltFire(Entity<UnderbarrelGunComponent> ent, EntityUid user)
    {
        return _combat.IsInCombatMode(user) && CanToggle(ent, user) && !ent.Comp.BreechOpen &&
               (!ent.Comp.RequireWielded || TryComp<WieldableComponent>(ent, out var wieldable) && wieldable.Wielded);
    }

    /// <summary>Стреляет из внутреннего ствола с обычными проверками оружия.</summary>
    public bool TryAltFire(Entity<UnderbarrelGunComponent> ent, EntityUid user, EntityCoordinates coordinates, EntityUid? target = null)
    {
        if (!CanAltFire(ent, user) || ent.Comp.LauncherEntity is not { } launcher ||
            !TryComp<GunComponent>(launcher, out var gun))
            return false;

        return _gun.AttemptShoot(user, (launcher, gun), coordinates, target);
    }

    private void OnExamined(Entity<UnderbarrelGunComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;
        args.PushMarkup(Loc.GetString(ent.Comp.Active ? "underbarrel-examine-launcher" : "underbarrel-examine-primary"));
    }

    private void OnShotAttempted(Entity<UnderbarrelLauncherComponent> ent, ref ShotAttemptedEvent args)
    {
        var rifle = Transform(ent).ParentUid;
        if (!TryComp<UnderbarrelGunComponent>(rifle, out var underbarrel) ||
            underbarrel.LauncherEntity != ent.Owner || underbarrel.BreechOpen ||
            _hands.GetActiveItem(args.User) != rifle ||
            underbarrel.RequireWielded && (!TryComp<WieldableComponent>(rifle, out var wieldable) || !wieldable.Wielded))
        {
            args.Cancel();
        }
    }

    /// <summary>Проверяет, может ли пользователь управлять удерживаемой винтовкой.</summary>
    public bool CanToggle(Entity<UnderbarrelGunComponent> ent, EntityUid user)
    {
        return _hands.GetActiveItem(user) == ent.Owner && _blocker.CanInteract(user, ent) &&
               _blocker.CanUseHeldEntity(user, ent) && ent.Comp.LauncherEntity is { } launcher &&
               !TerminatingOrDeleted(launcher) && Transform(launcher).ParentUid == ent.Owner && HasComp<GunComponent>(launcher);
    }

    /// <summary>Переключает выбранный ствол и сбрасывает предыдущую очередь выстрелов.</summary>
    public bool TryToggle(Entity<UnderbarrelGunComponent> ent, EntityUid user)
    {
        if (!CanToggle(ent, user) || ent.Comp.LauncherEntity is not { } launcher)
            return false;

        _gun.StopUnderbarrelShooting(ent, launcher);
        ent.Comp.Active = !ent.Comp.Active;
        Dirty(ent);
        UpdateAppearance(ent);
        _audio.PlayPredicted(ent.Comp.ToggleSound, ent, user);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Active ? "underbarrel-switched-launcher" : "underbarrel-switched-primary"), ent, user);
        return true;
    }

    /// <summary>Проверяет открытое состояние и совместимость боеприпаса.</summary>
    public bool CanLoad(Entity<UnderbarrelGunComponent> ent, EntityUid ammo)
    {
        return ent.Comp.BreechOpen && TryGetProvider(ent, out var launcher, out var provider) && _gun.CanInsertBallistic((launcher, provider), ammo);
    }

    /// <summary>Заряжает совместимый боеприпас во внутренний ствол.</summary>
    public bool TryLoad(Entity<UnderbarrelGunComponent> ent, EntityUid ammo, EntityUid user)
    {
        if (!CanLoad(ent, ammo) || !TryGetProvider(ent, out var launcher, out var provider))
            return false;
        return _gun.TryBallisticInsert((launcher, provider), ammo, user);
    }

    /// <summary>Проверяет возможность извлечения боеприпаса из открытого ствола.</summary>
    public bool CanEject(Entity<UnderbarrelGunComponent> ent)
    {
        return ent.Comp.BreechOpen && TryGetProvider(ent, out var launcher, out var provider) &&
               _gun.GetAmmoCount(launcher) > 0 && _gun.CanCycleBallistic((launcher, provider));
    }

    /// <summary>Извлекает боеприпас штатным механизмом баллистического оружия.</summary>
    public bool TryEject(Entity<UnderbarrelGunComponent> ent, EntityUid user)
    {
        if (!CanEject(ent) || !TryGetProvider(ent, out var launcher, out var provider))
            return false;
        return _gun.TryCycleBallistic((launcher, provider), _transform.GetMapCoordinates(ent), user);
    }

    private bool TryGetProvider(Entity<UnderbarrelGunComponent> ent, out EntityUid launcher, out BallisticAmmoProviderComponent provider)
    {
        launcher = ent.Comp.LauncherEntity ?? EntityUid.Invalid;
        if (launcher.IsValid() && !TerminatingOrDeleted(launcher) && Transform(launcher).ParentUid == ent.Owner &&
            TryComp<BallisticAmmoProviderComponent>(launcher, out var found))
        {
            provider = found;
            return true;
        }
        provider = default!;
        return false;
    }

    /// <summary>Проверяет возможность управления казённой частью.</summary>
    public bool CanToggleBreech(Entity<UnderbarrelGunComponent> ent, EntityUid user)
    {
        return CanToggle(ent, user);
    }

    /// <summary>Открывает или закрывает казённую часть подствольного ствола.</summary>
    public bool TryToggleBreech(Entity<UnderbarrelGunComponent> ent, EntityUid user)
    {
        if (!CanToggleBreech(ent, user) || ent.Comp.LauncherEntity is not { } launcher)
            return false;
        _gun.StopUnderbarrelShooting(ent, launcher);
        ent.Comp.BreechOpen = !ent.Comp.BreechOpen;
        Dirty(ent);
        UpdateAppearance(ent);
        if (ent.Comp.BreechOpen)
            TryEject(ent, user);
        _audio.PlayPredicted(ent.Comp.ToggleSound, ent, user);
        _popup.PopupEntity(Loc.GetString(ent.Comp.BreechOpen ? "underbarrel-breech-opened" : "underbarrel-breech-closed"), ent, user);
        return true;
    }

    private void UpdateAppearance(Entity<UnderbarrelGunComponent> ent)
    {
        if (!TryComp<AppearanceComponent>(ent, out var appearance))
            return;
        _appearance.SetData(ent, UnderbarrelGunVisuals.Active, ent.Comp.Active, appearance);
        _appearance.SetData(ent, UnderbarrelGunVisuals.BreechOpen, ent.Comp.BreechOpen, appearance);
    }
}
