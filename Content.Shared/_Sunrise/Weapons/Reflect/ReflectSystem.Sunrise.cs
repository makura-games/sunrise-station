using System.Numerics;
using Content.Shared._Sunrise.Events;
using Content.Shared.Database;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio;
using Robust.Shared.Physics.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Reflect;

public sealed partial class ReflectSystem
{
    /// <summary>
    /// Применяет отражение снаряда после прохождения проверок политики (угол/разброс, звук, логирование, метаданные и событие).
    /// </summary>
    public bool ApplyProjectileReflection(
        EntityUid reflector,
        EntityUid user,
        Entity<ProjectileComponent?> projectile,
        PhysicsComponent physics,
        Angle spread,
        ReflectType reflectType,
        SoundSpecifier? sound = null,
        bool showPopup = false,
        Angle? overrideAngle = null)
    {
        var existingVelocity = _physics.GetMapLinearVelocity(projectile, component: physics);
        var relativeVelocity = existingVelocity - _physics.GetMapLinearVelocity(user);

        if (overrideAngle is not null)
        {
            var worldOverrideAngle = _transform.GetWorldRotation(reflector) + overrideAngle.Value;
            var speed = relativeVelocity.Length();
            var newVelocity = new Vector2((float) Math.Cos(worldOverrideAngle), (float) Math.Sin(worldOverrideAngle)) * speed;

            var difference = newVelocity - existingVelocity;
            _physics.SetLinearVelocity(projectile, physics.LinearVelocity + difference, body: physics);

            var velocityAngle = (float) Math.Atan2(newVelocity.Y, newVelocity.X);
            _transform.SetWorldRotation(projectile, velocityAngle - overrideAngle.Value);
        }
        else
        {
            var rotation = _random.NextAngle(-spread / 2, spread / 2).Opposite();
            var newVelocity = rotation.RotateVec(relativeVelocity);

            var difference = newVelocity - existingVelocity;
            _physics.SetLinearVelocity(projectile, physics.LinearVelocity + difference, body: physics);

            var locRot = Transform(projectile).LocalRotation;
            var newRot = rotation.RotateVec(locRot.ToVec());
            _transform.SetLocalRotation(projectile, newRot.ToAngle());
        }

        if (_netManager.IsServer)
        {
            if (showPopup)
                _popup.PopupEntity(Loc.GetString("reflect-shot"), user);

            if (sound != null)
                _audio.PlayPvs(sound, user);
        }

        if (Resolve(projectile, ref projectile.Comp, false))
        {
            _adminLogger.Add(LogType.BulletHit, LogImpact.Medium, $"{ToPrettyString(user)} reflected {ToPrettyString(projectile)} from {ToPrettyString(projectile.Comp.Weapon)} shot by {projectile.Comp.Shooter}");

            projectile.Comp.Shooter = user;
            projectile.Comp.Weapon = user;
            Dirty(projectile, projectile.Comp);
            _projectileCover.ResetProjectileOrigin(projectile); // Sunrise added - учитываем отражённую траекторию

            var reflectedEv = new ReflectedEvent(projectile.Comp.Shooter, projectile.Comp.Weapon.Value, projectile.Comp.Damage, reflectType);
            RaiseLocalEvent(reflector, reflectedEv);
        }
        else
        {
            _adminLogger.Add(LogType.BulletHit, LogImpact.Medium, $"{ToPrettyString(user)} reflected {ToPrettyString(projectile)}");
        }

        return true;
    }

    /// <summary>
    /// Применяет отражение hitscan-выстрела после прохождения проверок политики (направление, звук и логирование).
    /// </summary>
    public Vector2 ApplyHitscanReflection(
        EntityUid reflector,
        EntityUid user,
        EntityUid? shooter,
        EntityUid shotSource,
        Vector2 direction,
        Angle spread,
        SoundSpecifier? sound = null,
        bool showPopup = false,
        Angle? overrideAngle = null)
    {
        if (_netManager.IsServer)
        {
            if (showPopup)
                _popup.PopupEntity(Loc.GetString("reflect-shot"), user);

            if (sound != null)
                _audio.PlayPvs(sound, user);
        }

        Vector2 newDirection;
        if (overrideAngle is { } newAngle)
        {
            var worldOverrideAngle = _transform.GetWorldRotation(reflector) + newAngle;
            newDirection = new Vector2((float) Math.Cos(worldOverrideAngle), (float) Math.Sin(worldOverrideAngle));
            newDirection = newDirection.Normalized();
        }
        else
        {
            var randomSpread = _random.NextAngle(-spread / 2, spread / 2);
            newDirection = -randomSpread.RotateVec(direction);
        }

        if (shooter != null)
            _adminLogger.Add(LogType.HitScanHit, LogImpact.Medium, $"{ToPrettyString(user)} reflected hitscan from {ToPrettyString(shotSource)} shot by {ToPrettyString(shooter.Value)}");
        else
            _adminLogger.Add(LogType.HitScanHit, LogImpact.Medium, $"{ToPrettyString(user)} reflected hitscan from {ToPrettyString(shotSource)}");

        return newDirection;
    }
}
