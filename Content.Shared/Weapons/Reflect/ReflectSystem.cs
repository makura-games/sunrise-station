using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._Sunrise.Events;
using Content.Shared._Starlight.Weapons.Cover.Systems; // Sunrise added - обновляем начало траектории после отражения
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Hands;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Content.Shared.Examine;
using Content.Shared.Localizations;

namespace Content.Shared.Weapons.Reflect;

/// <summary>
/// This handles reflecting projectiles and hitscan shots.
/// </summary>
public sealed partial class ReflectSystem : EntitySystem
{
    [Dependency] private SharedProjectileCoverSystem _projectileCover = default!; // Sunrise added - обновляем начало траектории после отражения
    [Dependency] private INetManager _netManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        Subs.SubscribeWithRelay<ReflectComponent, ProjectileReflectAttemptEvent>(OnReflectUserCollide, baseEvent: false);
        Subs.SubscribeWithRelay<ReflectComponent, HitScanReflectAttemptEvent>(OnReflectUserHitscan, baseEvent: false);
        SubscribeLocalEvent<ReflectComponent, ProjectileReflectAttemptEvent>(OnReflectCollide);
        SubscribeLocalEvent<ReflectComponent, HitScanReflectAttemptEvent>(OnReflectHitscan);

        SubscribeLocalEvent<ReflectComponent, GotEquippedEvent>(OnReflectEquipped);
        SubscribeLocalEvent<ReflectComponent, GotUnequippedEvent>(OnReflectUnequipped);
        SubscribeLocalEvent<ReflectComponent, GotEquippedHandEvent>(OnReflectHandEquipped);
        SubscribeLocalEvent<ReflectComponent, GotUnequippedHandEvent>(OnReflectHandUnequipped);
        SubscribeLocalEvent<ReflectComponent, ExaminedEvent>(OnExamine);
    }

    private void OnReflectUserCollide(Entity<ReflectComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!ent.Comp.InRightPlace)
            return; // only reflect when equipped correctly

        if (TryReflectProjectile(ent, ent.Owner, args.ProjUid))
            args.Cancelled = true;
    }

    private void OnReflectUserHitscan(Entity<ReflectComponent> ent, ref HitScanReflectAttemptEvent args)
    {
        if (args.Reflected)
            return;

        if (!ent.Comp.InRightPlace)
            return; // only reflect when equipped correctly

        if (TryReflectHitscan(ent, ent.Owner, args.Shooter, args.SourceItem, args.Direction, args.Reflective, out var dir))
        {
            args.Direction = dir.Value;
            args.Reflected = true;
            // Sunrise added start - сохраняем предмет, выполнивший отражение
            args.Reflector = ent.Owner;
            // Sunrise added end
        }
    }

    private void OnReflectCollide(Entity<ReflectComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (TryReflectProjectile(ent, ent.Owner, args.ProjUid))
            args.Cancelled = true;
    }

    private void OnReflectHitscan(Entity<ReflectComponent> ent, ref HitScanReflectAttemptEvent args)
    {
        if (args.Reflected)
            return;

        if (TryReflectHitscan(ent, ent.Owner, args.Shooter, args.SourceItem, args.Direction, args.Reflective, out var dir))
        {
            args.Direction = dir.Value;
            args.Reflected = true;
            // Sunrise added start - сохраняем предмет, выполнивший отражение
            args.Reflector = ent.Owner;
            // Sunrise added end
        }
    }

    private bool TryReflectProjectile(Entity<ReflectComponent> reflector, EntityUid user, Entity<ProjectileComponent?> projectile)
    {
        if (!TryComp<ReflectiveComponent>(projectile, out var reflective) ||
            (reflector.Comp.Reflects & reflective.Reflective) == 0x0 ||
            !_toggle.IsActivated(reflector.Owner) ||
            !_random.Prob(reflector.Comp.ReflectProb) ||
            !TryComp<PhysicsComponent>(projectile, out var physics))
        {
            return false;
        }

        // Sunrise edit start - делегируем применение отражения в общий метод
        return ApplyProjectileReflection(
            reflector.Owner,
            user,
            projectile,
            physics,
            reflector.Comp.Spread,
            reflective.Reflective,
            sound: reflector.Comp.SoundOnReflect,
            showPopup: true,
            overrideAngle: reflector.Comp.OverrideAngle);
        // Sunrise edit end
    }
    private bool TryReflectHitscan(
        Entity<ReflectComponent> reflector,
        EntityUid user,
        EntityUid? shooter,
        EntityUid shotSource,
        Vector2 direction,
        ReflectType hitscanReflectType,
        [NotNullWhen(true)] out Vector2? newDirection)
    {
        if ((reflector.Comp.Reflects & hitscanReflectType) == 0x0 ||
            !_toggle.IsActivated(reflector.Owner) ||
            !_random.Prob(reflector.Comp.ReflectProb))
        {
            newDirection = null;
            return false;
        }

        // Sunrise edit start - делегируем применение отражения hitscan в общий метод
        newDirection = ApplyHitscanReflection(
            reflector.Owner,
            user,
            shooter,
            shotSource,
            direction,
            reflector.Comp.Spread,
            sound: reflector.Comp.SoundOnReflect,
            showPopup: true,
            overrideAngle: reflector.Comp.OverrideAngle);
        // Sunrise edit end

        // Sunrise added start - отражённый луч поднимает то же событие, что и отражённый снаряд: на него подписаны частицы щитов
        var reflectedEv = new ReflectedEvent(shooter, shotSource, reflectType: hitscanReflectType);
        RaiseLocalEvent(reflector, reflectedEv);
        // Sunrise added end

        return true;
    }

    private void OnReflectEquipped(Entity<ReflectComponent> ent, ref GotEquippedEvent args)
    {
        ent.Comp.InRightPlace = (ent.Comp.SlotFlags & args.SlotFlags) == args.SlotFlags;
        Dirty(ent);
    }

    private void OnReflectUnequipped(Entity<ReflectComponent> ent, ref GotUnequippedEvent args)
    {
        ent.Comp.InRightPlace = false;
        Dirty(ent);
    }

    private void OnReflectHandEquipped(Entity<ReflectComponent> ent, ref GotEquippedHandEvent args)
    {
        ent.Comp.InRightPlace = ent.Comp.ReflectingInHands;
        Dirty(ent);
    }

    private void OnReflectHandUnequipped(Entity<ReflectComponent> ent, ref GotUnequippedHandEvent args)
    {
        ent.Comp.InRightPlace = false;
        Dirty(ent);
    }

    #region Examine
    private void OnExamine(Entity<ReflectComponent> ent, ref ExaminedEvent args)
    {
        // This isn't examine verb or something just because it looks too much bad.
        // Trust me, universal verb for the potential weapons, armor and walls looks awful.
        var value = MathF.Round(ent.Comp.ReflectProb * 100, 1);

        if (!_toggle.IsActivated(ent.Owner) || value == 0 || ent.Comp.Reflects == ReflectType.None)
            return;

        var compTypes = ent.Comp.Reflects.ToString().Split(", ");

        List<string> typeList = new(compTypes.Length);

        for (var i = 0; i < compTypes.Length; i++)
        {
            var type = Loc.GetString(("reflect-component-" + compTypes[i]).ToLower());
            typeList.Add(type);
        }

        var msg = ContentLocalizationManager.FormatList(typeList);

        args.PushMarkup(Loc.GetString("reflect-component-examine", ("value", value), ("type", msg)));
    }
    #endregion
}
